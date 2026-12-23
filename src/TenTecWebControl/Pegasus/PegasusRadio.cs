using System.Text.Json;

namespace TenTecWebControl.Pegasus;

public enum LinkStage { Disconnected, Starting, Monitor, Radio, Error }

/// <summary>
/// Runs the Pegasus: the start-up sequence from the guide (figure 2), the S-meter
/// poll (which also keeps the radio's keep-alive timer happy), sending setting changes,
/// and sending everything again when the radio restarts. Receive only.
/// </summary>
public sealed class PegasusRadio : IDisposable
{
    public const string SimulatorPort = "SIM";
    static readonly int[] Steps = [10, 50, 100, 500, 1000, 2500, 5000, 10000];

    readonly object _gate = new();
    readonly SettingsStore _store;
    readonly ILogger<PegasusRadio> _log;
    readonly LinkedList<string> _messages = new();

    RxSettings _settings;
    LinkStage _stage = LinkStage.Disconnected;
    string _port = "";
    string? _version;
    int? _meter;
    string _keypadEntry = "";
    string _status = "Not connected";
    CancellationTokenSource? _cts;
    Task? _loop;
    IPegasusLink? _link;

    public PegasusRadio(SettingsStore store, ILogger<PegasusRadio> log)
    {
        _store = store;
        _log = log;
        _settings = store.Load().Rx.Normalised();
        _port = store.Load().Port;
    }

    public object Snapshot()
    {
        lock (_gate)
        {
            return new
            {
                stage = _stage.ToString(),
                status = _status,
                port = _port,
                version = _version,
                meter = _meter,
                sUnits = _meter is int m ? PegasusProtocol.SUnits(m) : (double?)null,
                sLabel = _meter is int m2 ? PegasusProtocol.SLabel(m2) : "—",
                keypadEntry = _keypadEntry,
                settings = _settings,
                messages = _messages.ToArray(),
            };
        }
    }

    public RxSettings Settings { get { lock (_gate) return _settings; } }

    /// <summary>Change settings. They are sent by the radio loop; when not connected they are just remembered.</summary>
    public RxSettings Update(Func<RxSettings, RxSettings> change)
    {
        RxSettings next;
        lock (_gate)
        {
            next = change(_settings).Normalised();
            _settings = next;
        }
        _store.SaveSoon(new AppSettings { Port = _port, Rx = next });
        return next;
    }

    public void Tune(int steps) => Update(s => s with { FrequencyHz = s.FrequencyHz + steps * s.StepHz });

    public void SetMode(string mode) => Update(s => PegasusProtocol.Modes.Contains(mode) && s.Mode != mode
        ? s with { Mode = mode, FilterHz = PegasusProtocol.DefaultFilter[mode] }
        : s);

    public void Connect(string port)
    {
        Disconnect();
        lock (_gate)
        {
            _port = port;
            _stage = LinkStage.Starting;
            _status = "Connecting to " + port;
            _version = null;
            _meter = null;
            _cts = new CancellationTokenSource();
            var token = _cts.Token;
            _loop = Task.Run(() => Run(port, token));
        }
        _store.SaveSoon(new AppSettings { Port = port, Rx = Settings });
    }

    public void Disconnect()
    {
        Task? loop;
        lock (_gate)
        {
            _cts?.Cancel();
            loop = _loop;
            _loop = null;
        }
        try { loop?.Wait(3000); } catch (AggregateException) { }
    }

    /// <summary>Simulator only: pretend the radio was switched off and on.</summary>
    public bool SimulatePowerCycle()
    {
        if (_link is SimulatedPegasusLink sim) { sim.PowerCycle(); return true; }
        return false;
    }

    public bool SimulateKnob(short steps)
    {
        if (_link is SimulatedPegasusLink sim) { sim.TurnKnob(steps); return true; }
        return false;
    }

    void Note(string message)
    {
        _log.LogInformation("{Message}", message);
        lock (_gate)
        {
            _messages.AddFirst($"{DateTime.Now:HH:mm:ss} {message}");
            while (_messages.Count > 100) _messages.RemoveLast();
        }
    }

    void SetStage(LinkStage stage, string status)
    {
        lock (_gate) { _stage = stage; _status = status; }
    }

    void Run(string port, CancellationToken token)
    {
        var decoder = new PegasusDecoder();
        bool monitorMode = false;
        RxSettings? sent = null;
        DateTime nextPoll = DateTime.MinValue;
        DateTime? outstandingSince = null;
        bool silenceReported = false;

        void Send(byte[] cmd)
        {
            if (!PegasusProtocol.IsAllowed(cmd, monitorMode))
            {
                Note("Refused to send " + PegasusDecoder.Printable(cmd) + " (not a receive command)");
                return;
            }
            _link!.Write(cmd);
        }

        // Wait for one kind of reply, handling anything else that arrives meanwhile.
        PegasusEvent? WaitFor(Func<PegasusEvent, bool> want, TimeSpan timeout)
        {
            var end = DateTime.UtcNow + timeout;
            while (DateTime.UtcNow < end && !token.IsCancellationRequested)
                foreach (var e in decoder.Feed(_link!.Read()))
                {
                    if (want(e)) return e;
                    Note("While starting, the radio sent " + e.Kind + " " + e.Text);
                }
            return null;
        }

        void SendEverything(RxSettings s)
        {
            Send(PegasusProtocol.TransmitterOff);
            Send(PegasusProtocol.AmplifierLoopOff);
            foreach (var cmd in PegasusProtocol.AllSettings(s)) Send(cmd);
            sent = s;
        }

        // Radio program is running: switch the transmitter off, read the version, send all settings.
        void RadioStarted(bool restart)
        {
            monitorMode = false;
            Send(PegasusProtocol.TransmitterOff);
            Send(PegasusProtocol.QueryVersion);
            var v = WaitFor(e => e.Kind == PegasusEventKind.Version, TimeSpan.FromSeconds(2));
            lock (_gate) _version = v?.Text;
            SendEverything(Settings);
            SetStage(LinkStage.Radio, $"Receiving{(v is null ? "" : " (" + v.Value.Text + ")")}");
            Note(restart ? "The radio restarted; all settings sent again" : "Connected" + (v is null ? ", but the radio did not give its version" : ", " + v.Value.Text));
        }

        try
        {
            _link = port.Equals(SimulatorPort, StringComparison.OrdinalIgnoreCase)
                ? new SimulatedPegasusLink()
                : new SerialPegasusLink(port);
            Note("Opened " + port);
            if (token.WaitHandle.WaitOne(400)) return;

            // Guide figure 2: XX; if DSP START, run the radio program with P1 and wait for RADIO START.
            Send(PegasusProtocol.Restart);
            var start = WaitFor(e => e.Kind is PegasusEventKind.DspStart or PegasusEventKind.RadioStart, TimeSpan.FromSeconds(5));
            if (start is null) throw new IOException("No reply from the radio. Is it switched on, and is this the right port?");
            if (start.Value.Kind == PegasusEventKind.DspStart)
            {
                monitorMode = true;
                SetStage(LinkStage.Monitor, "Starting the radio program");
                Send(PegasusProtocol.RunRadioProgram);
                if (WaitFor(e => e.Kind == PegasusEventKind.RadioStart, TimeSpan.FromSeconds(5)) is null)
                    throw new IOException("The radio did not start its radio program (no RADIO START after P1)");
            }
            RadioStarted(restart: false);

            while (!token.IsCancellationRequested)
            {
                var now = DateTime.UtcNow;

                if (!monitorMode)
                {
                    var want = Settings;
                    if (sent is not null && want != sent)
                    {
                        foreach (var cmd in PegasusProtocol.Changes(sent, want)) Send(cmd);
                        sent = want;
                    }
                    // Poll the S-meter twice a second. This also resets the radio's 2 s keep-alive timer.
                    if (outstandingSince is null && now >= nextPoll)
                    {
                        Send(PegasusProtocol.QuerySignal);
                        outstandingSince = now;
                        nextPoll = now.AddMilliseconds(500);
                    }
                    if (outstandingSince is DateTime t && now - t > TimeSpan.FromSeconds(2))
                    {
                        if (!silenceReported) Note("The radio has stopped answering");
                        silenceReported = true;
                        lock (_gate) { _meter = null; _status = "No reply from the radio"; }
                        outstandingSince = null;
                    }
                }

                foreach (var e in decoder.Feed(_link.Read()))
                {
                    switch (e.Kind)
                    {
                        case PegasusEventKind.Meter:
                            outstandingSince = null;
                            if (silenceReported) { Note("The radio is answering again"); silenceReported = false; }
                            lock (_gate) { _meter = e.Value; if (_stage == LinkStage.Radio) _status = "Receiving" + (_version is null ? "" : $" ({_version})"); }
                            break;
                        case PegasusEventKind.DspStart:
                            // Power was cycled: the radio is back in SYSTEM/MONITOR mode with nothing set.
                            monitorMode = true;
                            outstandingSince = null;
                            lock (_gate) _meter = null;
                            SetStage(LinkStage.Monitor, "The radio restarted; starting its radio program");
                            Note("The radio restarted (DSP START)");
                            Send(PegasusProtocol.RunRadioProgram);
                            break;
                        case PegasusEventKind.RadioStart:
                            outstandingSince = null;
                            RadioStarted(restart: true);
                            break;
                        case PegasusEventKind.Encoder:
                            Tune(e.Value);
                            break;
                        case PegasusEventKind.Key:
                            Keypad(e.Value);
                            break;
                        case PegasusEventKind.TransmitReport:
                            Note("WARNING: the radio says it is transmitting. Sending transmitter off. Check the radio.");
                            Send(PegasusProtocol.TransmitterOff);
                            break;
                        case PegasusEventKind.Rejected:
                            Note("The radio rejected a command (Z)");
                            break;
                        case PegasusEventKind.Version:
                            break;
                        default:
                            Note("The radio sent something unexpected: " + e.Text);
                            break;
                    }
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or TimeoutException or ArgumentException)
        {
            Note("Error: " + ex.Message);
            SetStage(LinkStage.Error, ex.Message);
        }
        finally
        {
            if (_link is not null)
            {
                if (!monitorMode && sent is not null)
                {
                    // Leave the radio quiet and the transmitter off.
                    try { Send(PegasusProtocol.Volume(0)); Send(PegasusProtocol.TransmitterOff); } catch (Exception) { }
                }
                _link.Dispose();
                _link = null;
                Note("Closed " + port);
            }
            lock (_gate)
            {
                _meter = null;
                if (_stage != LinkStage.Error) { _stage = LinkStage.Disconnected; _status = "Not connected"; }
            }
        }
    }

    /// <summary>
    /// The optional 302 keypad: digits and '.' build a frequency in MHz, ENT tunes to it,
    /// F1 changes the tuning step, F2 the mode. Codes with the top bit set are key releases.
    /// Key codes from the guide's figure 5 and Rick's program.
    /// </summary>
    void Keypad(int code)
    {
        if ((code & 0x80) != 0) return;
        char c = (char)code;
        if (char.IsAsciiDigit(c) || c == '.')
        {
            lock (_gate) if (_keypadEntry.Length < 10) _keypadEntry += c;
            return;
        }
        switch (code)
        {
            case 0x0D:
                string entry;
                lock (_gate) { entry = _keypadEntry; _keypadEntry = ""; }
                if (double.TryParse(entry, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double mhz)
                    && mhz * 1e6 >= PegasusProtocol.MinHz && mhz * 1e6 <= PegasusProtocol.MaxHz)
                    Update(s => s with { FrequencyHz = (int)Math.Round(mhz * 1e6) });
                else
                    Note($"302 keypad: '{entry}' is not a frequency in MHz");
                break;
            case 0x11:
                Update(s => s with { StepHz = Steps[(Array.IndexOf(Steps, s.StepHz) + 1) % Steps.Length] });
                break;
            case 0x12:
                var modes = PegasusProtocol.Modes;
                SetMode(modes[(Array.IndexOf(modes, Settings.Mode) + 1) % modes.Length]);
                break;
            default:
                Note($"302 key 0x{code:X2} has no action yet");
                break;
        }
    }

    public void Dispose()
    {
        Disconnect();
        _store.Flush();
    }
}

public sealed record AppSettings
{
    public string Port { get; init; } = "";
    public RxSettings Rx { get; init; } = new();
}

/// <summary>Settings file in the user's local app data folder. Writes are delayed a second so a spinning knob doesn't hammer the disk.</summary>
public sealed class SettingsStore
{
    static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    readonly string _path;
    readonly object _gate = new();
    readonly Timer _timer;
    AppSettings? _pending;

    public SettingsStore(string? folder = null)
    {
        folder ??= Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MM5AGM", "Ten-Tec Web Control");
        Directory.CreateDirectory(folder);
        _path = Path.Combine(folder, "settings.json");
        _timer = new Timer(_ => Flush());
    }

    public AppSettings Load()
    {
        lock (_gate)
        {
            if (_pending is not null) return _pending;
            try
            {
                if (File.Exists(_path))
                    return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(_path)) ?? new();
            }
            catch (JsonException) { }
            return new();
        }
    }

    public void SaveSoon(AppSettings s)
    {
        lock (_gate) _pending = s;
        _timer.Change(1000, Timeout.Infinite);
    }

    public void Flush()
    {
        lock (_gate)
        {
            if (_pending is null) return;
            File.WriteAllText(_path, JsonSerializer.Serialize(_pending, Json));
            _pending = null;
        }
    }
}

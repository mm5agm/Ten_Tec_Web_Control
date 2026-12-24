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
    readonly Dictionary<string, Spot> _bandStack;
    List<Memory> _memories;
    char _vfo = 'A';            // the VFO in use; its frequency, mode and filter are in _settings
    Spot _otherVfo;             // the one not in use
    public const int MaxMemories = 100;

    public PegasusRadio(SettingsStore store, ILogger<PegasusRadio> log)
    {
        _store = store;
        _log = log;
        var saved = store.Load();
        _settings = saved.Rx.Normalised();
        _port = saved.Port;
        _bandStack = new(saved.BandStack ?? []);
        _memories = (saved.Memories ?? []).Take(MaxMemories).ToList();
        _vfo = saved.Vfo == "B" ? 'B' : 'A';
        _otherVfo = saved.OtherVfo is Spot o
            ? SpotOf((_settings with { FrequencyHz = o.FrequencyHz, Mode = o.Mode, FilterHz = o.FilterHz }).Normalised())
            : SpotOf(_settings);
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
                vfo = _vfo.ToString(),
                otherVfo = _otherVfo,
                memories = _memories.ToArray(),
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
            // Band stack: remember where we were on each band.
            if (Bands.Find(next.FrequencyHz) is Band band)
                _bandStack[band.Name] = new Spot(next.FrequencyHz, next.Mode, next.FilterHz);
        }
        Save();
        return next;
    }

    void Save()
    {
        lock (_gate)
            _store.SaveSoon(new AppSettings { Port = _port, Rx = _settings, BandStack = new(_bandStack), Memories = [.. _memories],
                Vfo = _vfo.ToString(), OtherVfo = _otherVfo });
    }

    static Spot SpotOf(RxSettings s) => new(s.FrequencyHz, s.Mode, s.FilterHz);

    /// <summary>
    /// Use VFO A or B. The Pegasus has one receiver and no VFOs, so the app keeps the other one's
    /// frequency, mode and filter and tunes the receiver to it. Everything else (RIT, gains) is shared.
    /// </summary>
    public RxSettings? SelectVfo(string? name)
    {
        if (name is not ("A" or "B")) return null;
        lock (_gate)
        {
            if (_vfo == name[0]) return _settings;
            var next = _otherVfo;
            _otherVfo = SpotOf(_settings);
            _vfo = name[0];
            return GoTo(next);
        }
    }

    /// <summary>Copy the VFO in use to the other one.</summary>
    public Spot CopyVfo()
    {
        Spot copy;
        lock (_gate) copy = _otherVfo = SpotOf(_settings);
        Save();
        return copy;
    }

    RxSettings GoTo(Spot spot) => Update(s => s with { FrequencyHz = spot.FrequencyHz, Mode = spot.Mode, FilterHz = spot.FilterHz });

    /// <summary>Band button: back to the last spot used on that band, or the band's start.</summary>
    public RxSettings? PickBand(string name)
    {
        if (Bands.Named(name) is not Band band) return null;
        Spot spot;
        lock (_gate) spot = Bands.Recall(band, _bandStack);
        return GoTo(spot);
    }

    public IReadOnlyList<Memory> Memories { get { lock (_gate) return [.. _memories]; } }

    /// <summary>Save the current frequency, mode and filter as a new memory. Null when the list is full.</summary>
    public Memory? SaveMemory(string? name)
    {
        Memory m;
        lock (_gate)
        {
            if (_memories.Count >= MaxMemories) return null;
            var s = _settings;
            int id = _memories.Count == 0 ? 1 : _memories.Max(x => x.Id) + 1;
            m = new Memory(id, CleanName(name, s), s.FrequencyHz, s.Mode, s.FilterHz);
            _memories.Add(m);
        }
        Save();
        return m;
    }

    public bool RenameMemory(int id, string? name)
    {
        lock (_gate)
        {
            int i = _memories.FindIndex(x => x.Id == id);
            if (i < 0) return false;
            var m = _memories[i];
            _memories[i] = m with { Name = CleanName(name, new RxSettings { FrequencyHz = m.FrequencyHz, Mode = m.Mode }) };
        }
        Save();
        return true;
    }

    public bool DeleteMemory(int id)
    {
        lock (_gate)
            if (_memories.RemoveAll(x => x.Id == id) == 0) return false;
        Save();
        return true;
    }

    public RxSettings? RecallMemory(int id)
    {
        Memory? m;
        lock (_gate) m = _memories.Find(x => x.Id == id);
        return m is null ? null : GoTo(new Spot(m.FrequencyHz, m.Mode, m.FilterHz));
    }

    /// <summary>Trimmed, at most 24 characters; a blank name becomes e.g. "14.074 USB".</summary>
    public static string CleanName(string? name, RxSettings s)
    {
        string n = new string((name ?? "").Where(c => !char.IsControl(c)).ToArray()).Trim();
        if (n.Length == 0) n = string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{s.FrequencyHz / 1e6:0.000###} {s.Mode}");
        return n.Length > 24 ? n[..24].TrimEnd() : n;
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
        Save();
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
    public Dictionary<string, Spot>? BandStack { get; init; }
    public List<Memory>? Memories { get; init; }
    public string Vfo { get; init; } = "A";
    public Spot? OtherVfo { get; init; }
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

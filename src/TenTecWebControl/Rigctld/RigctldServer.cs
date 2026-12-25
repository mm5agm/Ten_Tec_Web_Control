using System.Globalization;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using TenTecWebControl.Pegasus;

namespace TenTecWebControl.Rigctld;

/// <summary>
/// The CAT port for WSJT-X and loggers, the same way Yaesu Web Control does it: the program is set
/// to "Hamlib NET rigctl" at localhost:4532. Only programs on this PC may connect unless the operator
/// allows others, because this port can key the transmitter (once transmit is unlocked on the page).
/// </summary>
public sealed class RigctldServer(PegasusRadio radio, ILogger<RigctldServer> log) : BackgroundService
{
    public const int DefaultPort = 4532;
    static readonly TimeSpan BindRetry = TimeSpan.FromSeconds(2);
    readonly int _port = int.TryParse(Environment.GetEnvironmentVariable("TTWC_CAT_PORT"), out int p) && p is > 0 and < 65536 ? p : DefaultPort;
    int _clients;
    string? _problem;

    void ShowStatus(bool listening) => radio.CatStatus = new { port = _port, listening, clients = _clients, problem = _problem };

    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        ShowStatus(false);
        TcpListener? listener = null;
        try
        {
            while (listener is null)
            {
                var l = new TcpListener(IPAddress.Any, _port);
                try { l.Start(); listener = l; }
                catch (SocketException ex)
                {
                    l.Stop();
                    if (_problem is null) log.LogWarning("CAT port {Port} can't be opened: {Why}. Trying again every 2 s", _port, ex.Message);
                    _problem = $"Port {_port} is in use by another program. Trying again";
                    ShowStatus(false);
                    await Task.Delay(BindRetry, stop);
                }
            }
            _problem = null;
            ShowStatus(true);
            log.LogInformation("CAT port {Port} is open for WSJT-X and loggers", _port);
            while (true)
            {
                var client = await listener.AcceptTcpClientAsync(stop);
                var from = client.Client.RemoteEndPoint as IPEndPoint;
                if (!MayConnect(from?.Address, radio.Transmit.AllowNetwork))
                {
                    log.LogWarning("CAT port: refused {From}. Only programs on this PC may connect unless you allow others on the page", from);
                    client.Dispose();
                    continue;
                }
                _ = Task.Run(() => Serve(client, from?.ToString() ?? "unknown", stop), CancellationToken.None);
            }
        }
        catch (OperationCanceledException) { }
        finally { listener?.Stop(); }
    }

    /// <summary>True from this PC (loopback, or one of its own addresses), or from anywhere when allowed.</summary>
    public static bool MayConnect(IPAddress? from, bool allowNetwork)
    {
        if (allowNetwork) return true;
        if (from is null) return false;
        return IPAddress.IsLoopback(from) || NetworkInterface.GetAllNetworkInterfaces()
            .SelectMany(n => n.GetIPProperties().UnicastAddresses).Any(a => a.Address.Equals(from));
    }

    async Task Serve(TcpClient client, string id, CancellationToken stop)
    {
        Interlocked.Increment(ref _clients);
        ShowStatus(true);
        log.LogInformation("CAT port: {Id} connected", id);
        var session = new RigctldSession(radio, id);
        try
        {
            client.NoDelay = true;
            var stream = client.GetStream();
            var buffer = new byte[1024];
            var pending = new StringBuilder();
            while (true)
            {
                int n = await stream.ReadAsync(buffer, stop);
                if (n == 0) break;
                foreach (string line in RigctldProtocol.TakeLines(pending, Encoding.ASCII.GetString(buffer, 0, n)))
                {
                    // A web page could aim an HTTP request at this port with commands hidden in it.
                    if (line.Contains("HTTP/1.", StringComparison.OrdinalIgnoreCase)) throw new IOException("a web browser, not a CAT program");
                    string reply = RigctldProtocol.Answer(line, session.Command);
                    log.LogDebug("CAT port {Id}: {Line} -> {Reply}", id, line, reply);
                    await stream.WriteAsync(Encoding.ASCII.GetBytes(reply + "\n"), stop);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or SocketException or OperationCanceledException or ObjectDisposedException) { }
        finally
        {
            session.Close();        // lets go of PTT if this program was holding it
            client.Dispose();
            Interlocked.Decrement(ref _clients);
            ShowStatus(true);
            log.LogInformation("CAT port: {Id} disconnected", id);
        }
    }
}

/// <summary>One connected program: its commands, and what it has set.</summary>
public sealed class RigctldSession(PegasusRadio radio, string id)
{
    const string Ok = "RPRT 0", Invalid = "RPRT -1", Rejected = "RPRT -9", NotAvailable = "RPRT -11";
    /// <summary>The receive filter for a data mode: wide enough for the whole FT8 part of the band.</summary>
    public const int DataFilterHz = 3000;
    /// <summary>A set_freq this close to the radio is WSJT-X following the operator, not moving the radio.</summary>
    const int FollowHz = 50;
    /// <summary>This far from where the program last put the radio, its data mode is not put back.</summary>
    const int AwayHz = 5000;

    int? _home;             // where this program last tuned the radio
    string? _dataMode;      // "PKTUSB" and so on, if that is what this program set
    bool _setSplit;
    bool _onB;              // this program has selected VFO B, as Hamlib does for a moment to set the split frequency

    public void Close()
    {
        radio.UnkeyIfOwner(id);
        if (_setSplit) radio.SplitHz = null;
    }

    public string Command(string name, string[] args, string? vfo)
    {
        string? arg = args.Length > 0 ? args[0] : null;
        bool onB = vfo is null or "currVFO" or "VFO" ? _onB : RigctldProtocol.IsVfoB(vfo);
        var s = radio.Settings;
        switch (name)
        {
            case "get_freq": return onB ? OtherHz().ToString() : s.FrequencyHz.ToString();
            case "set_freq": return !onB ? SetFrequency(arg) : radio.SplitHz is null ? Invalid : SetSplit(arg);
            case "get_mode": return onB ? $"{radio.OtherVfo.Mode}\n{radio.OtherVfo.FilterHz}" : ModeReply(s);
            case "set_mode": return onB ? SameMode(arg) : SetMode(arg, args.Length > 1 ? args[1] : null);
            case "get_vfo": return _onB ? "VFOB" : "VFOA";
            case "set_vfo":
                // Only what this program means by "the VFO"; it does not move the receiver to VFO B.
                if (arg == "?") return "VFOA VFOB \n" + Ok;
                if (arg is null) return Invalid;
                if (arg is not ("currVFO" or "VFO")) _onB = RigctldProtocol.IsVfoB(arg);
                return Ok;
            case "get_vfo_info":
                bool b = RigctldProtocol.IsVfoB(arg);
                return $"{(b ? OtherHz() : s.FrequencyHz)}\n{(b ? $"{radio.OtherVfo.Mode}\n{radio.OtherVfo.FilterHz}" : ModeReply(s))}\n{(radio.SplitHz is null ? 0 : 1)}\n0";

            case "get_ptt": return radio.Transmitting ? "1" : "0";
            case "set_ptt":
                // 0 is off; 1, 2 (microphone) and 3 (data) are all on. WSJT-X sends 1 or 3.
                if (!int.TryParse(arg, out int ptt)) return Invalid;
                if (ptt == 0) { radio.Unkey(); return Ok; }
                return radio.Key(id) is null ? Ok : Rejected;

            case "get_split_vfo": return radio.SplitHz is null ? "0\nVFOA" : "1\nVFOB";
            case "set_split_vfo":
                if (arg is not ("0" or "1")) return Invalid;
                _setSplit = arg == "1";
                radio.SplitHz = _setSplit ? radio.SplitHz ?? s.FrequencyHz : null;
                return Ok;
            case "get_split_freq": return (radio.SplitHz ?? s.FrequencyHz).ToString();
            case "set_split_freq": return SetSplit(arg);
            case "get_split_mode": return ModeReply(s);
            case "set_split_mode": return SameMode(arg);

            case "get_rit": return (s.Rit ? s.RitHz : 0).ToString();
            case "set_rit":
                if (!int.TryParse(arg, out int rit) || Math.Abs(rit) > RxSettings.MaxRitHz) return Invalid;
                radio.Update(x => x with { Rit = rit != 0, RitHz = rit == 0 ? x.RitHz : rit });
                return Ok;
            case "get_xit": return "0";
            case "set_xit": return arg == "0" ? Ok : NotAvailable;

            case "get_level":       // dB relative to S9
                return arg?.ToUpperInvariant() == "STRENGTH" ? ((int)Math.Round(((radio.SUnits ?? 0) - 9) * 6)).ToString() : NotAvailable;
            case "get_powerstat": return "1";
            case "chk_vfo": return "0";
            case "get_lock_mode": return "0\n" + Ok;
            case "set_lock_mode": return Ok;
            case "get_info": return "Ten-Tec Pegasus 550 (Ten-Tec Web Control)";
            case "dump_state": return DumpState;
            default: return NotAvailable;
        }
    }

    int OtherHz() => radio.SplitHz ?? radio.OtherVfo.FrequencyHz;

    string SetSplit(string? text)
    {
        if (ParseHz(text) is not int hz) return Invalid;
        _setSplit = true;
        radio.SplitHz = hz;
        return Ok;
    }

    // The radio transmits in the mode it receives in.
    string SameMode(string? hamlib) => hamlib is not null && RadioMode(hamlib) == radio.Settings.Mode ? Ok : Invalid;

    // Hamlib sends frequencies as decimals: "14074000.000000".
    static int? ParseHz(string? text) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double hz)
        && Math.Round(hz) is >= PegasusProtocol.MinHz and <= PegasusProtocol.MaxHz ? (int)Math.Round(hz) : null;

    string SetFrequency(string? text)
    {
        if (ParseHz(text) is not int hz) return Invalid;
        if (_home is null || Math.Abs(hz - radio.Settings.FrequencyHz) > FollowHz) _home = hz;
        radio.Update(s => s with { FrequencyHz = hz });
        return Ok;
    }

    /// <summary>The Pegasus mode for a Hamlib one, or null. It has no data modes: they are USB, LSB and FM with sound card audio.</summary>
    public static string? RadioMode(string hamlib) => hamlib.ToUpperInvariant() switch
    {
        "PKTUSB" => "USB",
        "PKTLSB" => "LSB",
        "PKTFM" => "FM",
        var m when PegasusProtocol.Modes.Contains(m) => m,
        _ => null,
    };

    // A program that set PKTUSB is told PKTUSB, or it would keep setting it.
    string ModeReply(RxSettings s) =>
        $"{(_dataMode is not null && RadioMode(_dataMode) == s.Mode ? _dataMode : s.Mode)}\n{s.FilterHz}";

    string SetMode(string? hamlib, string? passband)
    {
        if (hamlib is null || RadioMode(hamlib) is not string mode) return Invalid;
        bool data = hamlib.StartsWith("PKT", StringComparison.OrdinalIgnoreCase);

        // WSJT-X sets its data mode again whenever the operator tunes. If they have gone well away from where
        // it last put the radio (to a CW spot, say), leave their mode alone. Not an error: WSJT-X would show a box.
        if (data && _home is int home && Math.Abs(radio.Settings.FrequencyHz - home) > AwayHz) return Ok;

        bool newData = data && !hamlib.Equals(_dataMode, StringComparison.OrdinalIgnoreCase);
        _dataMode = data ? hamlib.ToUpperInvariant() : null;
        radio.SetMode(mode);
        // The passband is Hz, or 0 (the usual) or -1 (leave it).
        int? filter = int.TryParse(passband, out int hz) && hz > 0 ? PegasusProtocol.Filters.MinBy(f => Math.Abs(f - hz))
            : newData && mode != "FM" ? DataFilterHz : null;
        if (filter is int f2) radio.Update(s => s with { FilterHz = f2 });
        return Ok;
    }

    // What Hamlib asks for first: ranges, modes (0x1c2f = AM CW USB LSB FM and the three PKT ones) and abilities.
    static readonly string DumpState = string.Join("\n",
        "0",                    // protocol version
        "2",                    // rig model: NET rigctl
        "0",                    // ITU region
        "100000.000000 30000000.000000 0x1c2f -1 -1 0x10000003 0x3",            // receive range
        "0 0 0 0 0 0 0",
        "1800000.000000 29700000.000000 0xc0c 5000 100000 0x10000003 0x3",      // transmit: USB and LSB, 5-100 W in mW
        "0 0 0 0 0 0 0",
        "0 0",                  // tuning steps
        "0 0",                  // filters
        "9990",                 // max RIT
        "0",                    // max XIT
        "0",                    // max IF shift
        "0",                    // announces
        "0",                    // preamp
        "0",                    // attenuator
        "0x0", "0x0",           // get, set function
        "0x40000000", "0x0",    // get level (STRENGTH), set level
        "0x0", "0x0");          // get, set parameter
}

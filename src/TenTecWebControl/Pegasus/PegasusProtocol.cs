using System.Text;

namespace TenTecWebControl.Pegasus;

/// <summary>
/// Pegasus (Model 550) receive commands, from the Pegasus Programmer's
/// Reference Guide rev 2 (docs/manuals/550PRG2.pdf), checked against Rick
/// W2JAZ's v0.5S program, which has run on a real 550 (firmware VER 1201).
///
/// Nothing in this file builds a transmit command; those are in PegasusTransmit.cs.
/// <see cref="IsAllowed"/> refuses every command that could key the radio or change
/// a transmit setting, unless the operator has unlocked transmit.
/// </summary>
public static class PegasusProtocol
{
    public const int MinHz = 100_000;
    public const int MaxHz = 30_000_000;

    /// <summary>Receive filter bandwidths in Hz, indexed by filter number (guide table 3).</summary>
    public static readonly int[] Filters =
    [
        6000, 5700, 5400, 5100, 4800, 4500, 4200, 3900, 3600, 3300, 3000, 2850,
        2700, 2550, 2400, 2250, 2100, 1950, 1800, 1650, 1500, 1350, 1200, 1050,
        900, 750, 675, 600, 525, 450, 375, 330, 300, 8000,
    ];

    public static readonly string[] Modes = ["AM", "USB", "LSB", "CW", "FM"];

    public static readonly Dictionary<string, int> DefaultFilter = new()
    {
        ["AM"] = 6000, ["USB"] = 2400, ["LSB"] = 2400, ["CW"] = 525, ["FM"] = 8000,
    };

    /// <summary>CW pitch (the guide's Cbfo) used in the tuning sum, as in Rick's program.</summary>
    public const int CwPitchHz = 600;

    static int ModeCorrection(string mode) => mode switch
    {
        "USB" => 1,
        "LSB" or "CW" => -1,
        _ => 0,
    };

    /// <summary>
    /// The receive tuning command: 'N' coarse fine bfo CR, each 16 bit, high byte first.
    /// The guide's fine-factor sum mixes MHz and Hz; this follows Rick's
    /// corrected form (the residual in Hz times 5.46), which tunes correctly on his radio.
    /// </summary>
    public static byte[] Tuning(int hz, string mode, int filterHz)
    {
        if (hz < MinHz || hz > MaxHz) throw new ArgumentOutOfRangeException(nameof(hz));
        if (!Modes.Contains(mode)) throw new ArgumentException("Unknown mode " + mode, nameof(mode));
        if (!Filters.Contains(filterHz)) throw new ArgumentException("Unknown filter " + filterHz, nameof(filterHz));

        double cwBfo = mode == "CW" ? CwPitchHz : 0;
        double filterCorrection = filterHz / 2.0 + 200;
        double adj = hz - 1250 + ModeCorrection(mode) * (filterCorrection + cwBfo);
        int coarse = (int)Math.Floor(adj / 2500) + 18000;
        int fine = (int)((adj % 2500) * 5.46);
        int bfo = (int)((filterCorrection + cwBfo + 8000) * 2.73);
        return
        [
            (byte)'N',
            (byte)(coarse >> 8), (byte)coarse,
            (byte)(fine >> 8), (byte)fine,
            (byte)(bfo >> 8), (byte)bfo,
            0x0D,
        ];
    }

    static byte[] Ascii(string s) => Encoding.ASCII.GetBytes(s + "\r");
    static byte[] Binary(char c, int n) => [(byte)c, (byte)n, 0x0D];

    public static readonly byte[] Restart = Ascii("XX");
    public static readonly byte[] RunRadioProgram = Ascii("P1"); // only ever sent in SYSTEM/MONITOR mode
    public static readonly byte[] TransmitterOff = Ascii("#0");
    public static readonly byte[] AmplifierLoopOff = Ascii("#2");
    public static readonly byte[] QueryVersion = Ascii("?V");
    public static readonly byte[] QuerySignal = Ascii("?S");

    /// <summary>
    /// 'M' sets receive and transmit mode together. Transmit mode is left at USB ('1'),
    /// as in Rick's program; it means nothing while the transmitter is off.
    /// </summary>
    public static byte[] Mode(string mode)
    {
        int n = Array.IndexOf(Modes, mode);
        if (n < 0) throw new ArgumentException("Unknown mode " + mode, nameof(mode));
        return Ascii($"M{n}1");
    }

    public static byte[] Filter(int filterHz)
    {
        int n = Array.IndexOf(Filters, filterHz);
        if (n < 0) throw new ArgumentException("Unknown filter " + filterHz, nameof(filterHz));
        return Binary('W', n);
    }

    /// <summary>RF gain 0-100 %. The radio's A command is attenuation: 0 is full gain, 255 minimum.</summary>
    public static byte[] RfGain(int percent) => Binary('A', 255 - (int)Math.Round(Math.Clamp(percent, 0, 100) * 2.55, MidpointRounding.ToEven));

    /// <summary>
    /// Speaker volume 0-100 %. The radio's V command takes 0-255, but on a real Pegasus
    /// nothing was heard until nearly 30 % of that (about 76). So 0 is silent and the rest
    /// of the slider covers 64-255: the sound comes in at around 6 %, and 100 % is still full.
    /// </summary>
    public static byte[] Volume(int percent) => Binary('V', percent <= 0 ? 0
        : (int)Math.Round(64 + Math.Min(percent, 100) * 1.91, MidpointRounding.ToEven));

    public static byte[] Agc(int agc) => Ascii($"G{Math.Clamp(agc, 1, 3)}"); // 1 slow, 2 medium, 3 fast
    public static byte[] NoiseReductionAndNotch(bool nr, bool an) => Ascii($"K{(nr ? 1 : 0)}{(an ? 1 : 0)}");
    public static byte[] NoiseBlanker(int level) => Binary('D', Math.Clamp(level, 0, 7));
    public static byte[] Attenuator(bool on) => Ascii(on ? "B1" : "B0");
    public static byte[] Squelch(int sUnits) => Binary('S', Math.Clamp(sUnits, 0, 19));
    public static readonly byte[] LineLevelFull = Binary('L', 0);

    /// <summary>
    /// Every command, in the guide's recommended order: tuning-related settings first,
    /// tuning factors after them, volume last so nothing is heard before the radio is set.
    /// </summary>
    public static List<byte[]> AllSettings(RxSettings s) =>
    [
        TransmitterOff,
        LineLevelFull,
        Attenuator(s.Attenuator),
        Squelch(s.Squelch),
        Mode(s.Mode),
        Filter(s.FilterHz),
        Tuning(s.ReceiveHz, s.Mode, s.FilterHz),
        RfGain(s.RfGain),
        Agc(s.Agc),
        NoiseReductionAndNotch(s.NoiseReduction, s.AutoNotch),
        NoiseBlanker(s.NoiseBlanker),
        Volume(s.Volume),
    ];

    /// <summary>Only the commands needed to go from one set of settings to another.</summary>
    public static List<byte[]> Changes(RxSettings from, RxSettings to)
    {
        var a = AllSettings(from);
        var b = AllSettings(to);
        var result = new List<byte[]>();
        bool retune = from.Mode != to.Mode || from.FilterHz != to.FilterHz;
        for (int i = 1; i < b.Count; i++)
        {
            bool isTuning = b[i][0] == (byte)'N';
            if (!a[i].AsSpan().SequenceEqual(b[i]) || (isTuning && retune)) result.Add(b[i]);
        }
        return result;
    }

    /// <summary>
    /// The safety guard. In radio mode only these receive commands may be sent, plus the few in
    /// <see cref="PegasusTransmit.IsAllowed"/> once transmit is unlocked. Refused while locked, among others:
    /// #1 (transmitter on), Q1 (key), T (transmit tuning), P (in radio mode this is output power),
    /// C (transmit filter), O and Y. Always refused: U (VOX), E, H, J, F, #3, #6 and #8/#9 (keep-alive).
    /// </summary>
    public static bool IsAllowed(ReadOnlySpan<byte> cmd, bool monitorMode, TransmitState transmit = TransmitState.Locked)
    {
        if (cmd.Length < 2 || cmd[^1] != 0x0D) return false;
        if (cmd.SequenceEqual(Restart)) return true;
        if (monitorMode) return cmd.SequenceEqual(RunRadioProgram);

        byte c = cmd[0];
        int len = cmd.Length;
        return c switch
        {
            (byte)'#' => cmd.SequenceEqual(TransmitterOff) || cmd.SequenceEqual(AmplifierLoopOff) || PegasusTransmit.IsAllowed(cmd, transmit),
            (byte)'?' => cmd.SequenceEqual(QueryVersion) || cmd.SequenceEqual(QuerySignal),
            (byte)'N' => len == 8,
            (byte)'M' => len == 4 && cmd[1] is >= (byte)'0' and <= (byte)'4' && cmd[2] is >= (byte)'0' and <= (byte)'4',
            (byte)'W' => len == 3 && cmd[1] <= 33,
            (byte)'A' or (byte)'V' => len == 3,
            (byte)'L' => len == 3 && cmd[1] <= 63,
            (byte)'S' => len == 3 && cmd[1] <= 19,
            (byte)'D' => len == 3 && cmd[1] <= 7,
            (byte)'G' => len == 3 && cmd[1] is >= (byte)'1' and <= (byte)'3',
            (byte)'B' => len == 3 && cmd[1] is (byte)'0' or (byte)'1',
            (byte)'K' => len == 4 && cmd[1] is (byte)'0' or (byte)'1' && cmd[2] is (byte)'0' or (byte)'1',
            _ => PegasusTransmit.IsAllowed(cmd, transmit),
        };
    }

    /// <summary>The S report is 'S' and four hex digits; Rick measured it as S units times 256.</summary>
    public static double SUnits(int raw) => raw / 256.0;

    public static string SLabel(int raw)
    {
        double s = SUnits(raw);
        return s <= 9 ? $"S{s:0.0}" : $"S9+{(s - 9) * 6:0}dB";
    }
}

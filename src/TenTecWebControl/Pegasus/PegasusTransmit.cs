using System.Text;

namespace TenTecWebControl.Pegasus;

/// <summary>What the app may send. Locked is the start-up state, and refuses every transmit command.</summary>
public enum TransmitState { Locked, Unlocked, Keyed }

/// <summary>Transmit settings kept between runs. The lock is not one of them: it is always on at start-up.</summary>
public sealed record TxSettings
{
    public int PowerPercent { get; init; } = 10;    // of the radio's own 0-255 power setting, not watts
    public int AudioGain { get; init; } = 7;        // 0-15, the ACCESSORY socket's audio input
    public bool AllowNetwork { get; init; }         // WSJT-X and loggers on another PC may use the CAT port

    public TxSettings Normalised() => this with
    {
        PowerPercent = Math.Clamp(PowerPercent, 0, 100),
        AudioGain = Math.Clamp(AudioGain, 0, 15),
    };
}

/// <summary>
/// Pegasus transmit commands for sound card modes (WSJT-X), from the Programmer's Guide and
/// Rick W2JAZ's bench tests. On a real 550 only one-second CW pulses into a dummy load have been
/// sent with these commands (Rick's program); USB and LSB with audio have not been tried.
/// </summary>
public static class PegasusTransmit
{
    /// <summary>Transmit filter: 2400 Hz, which with its 1500 Hz centre passes about 300-2700 Hz of audio.</summary>
    public const int FilterHz = 2400;
    const int CentreHz = 1500;                      // max(1500, FilterHz / 2 + 200)
    const int LowAudioHz = 300, HighAudioHz = 2700;

    public static readonly byte[] TransmitterOn = "#1\r"u8.ToArray();
    public static readonly byte[] KeyDown = "Q1\r"u8.ToArray();
    public static readonly byte[] KeyUp = "Q0\r"u8.ToArray();
    public static readonly byte[] ProcessorOff = [(byte)'Y', 0, 0x0D];
    /// <summary>'C' + filter number. The guide numbers transmit filters like the receive ones: 7 is 3900 Hz, 14 is 2400 Hz.</summary>
    public static readonly byte[] Filter = [(byte)'C', (byte)Array.IndexOf(PegasusProtocol.Filters, FilterHz), 0x0D];

    public static byte[] Power(int percent) =>
        [(byte)'P', (byte)Math.Round(Math.Clamp(percent, 0, 100) * 2.55, MidpointRounding.ToEven), 0x0D];

    /// <summary>Transmit audio from the ACCESSORY socket ('1'), never the microphone.</summary>
    public static byte[] AccessoryAudio(int gain) => [(byte)'O', (byte)'1', (byte)Math.Clamp(gain, 0, 15), 0x0D];

    /// <summary>
    /// 'T' coarse fine bfo CR. The sum in the guide does not match what Ten-Tec's own program sends;
    /// this is Rick's corrected one, checked against that program's CW commands. For USB and LSB it
    /// has been checked against Hamlib's tt550.c only.
    /// </summary>
    public static byte[] Tuning(int hz, string mode)
    {
        if (!CanSend(mode)) throw new ArgumentException("Transmit is USB or LSB only", nameof(mode));
        if (hz < PegasusProtocol.MinHz || hz > PegasusProtocol.MaxHz) throw new ArgumentOutOfRangeException(nameof(hz));
        return TuningBytes(hz - 1250 + (mode == "USB" ? CentreHz : -CentreHz), CentreHz);
    }

    public static byte[] TuningBytes(int adjustedHz, int bfoHz)
    {
        int coarse = adjustedHz / 2500 + 18000, fine = adjustedHz % 2500 * 546 / 100, bfo = bfoHz * 273 / 100;
        return [(byte)'T', (byte)(coarse >> 8), (byte)coarse, (byte)(fine >> 8), (byte)fine, (byte)(bfo >> 8), (byte)bfo, 0x0D];
    }

    public static bool CanSend(string mode) => mode is "USB" or "LSB";

    /// <summary>
    /// Why the radio must not transmit here, or null if it may. The whole signal has to be inside a
    /// ham band, not just the dial frequency. The edges are the widest in use (Bands.cs); keeping to
    /// the licence is up to the operator.
    /// </summary>
    public static string? WhyNot(int hz, int dialHz, string mode)
    {
        if (!CanSend(mode)) return $"transmit works in USB and LSB only, and the mode is {mode}";
        int low = mode == "USB" ? hz + LowAudioHz : hz - HighAudioHz;
        int high = mode == "USB" ? hz + HighAudioHz : hz - LowAudioHz;
        if (Bands.Find(low) is not Band band || Bands.Find(high) != band)
            return FormattableString.Invariant($"{hz / 1e6:0.000###} MHz {mode} is not inside a ham band");
        if (Bands.Find(dialHz) != band && Bands.Find(dialHz + (mode == "USB" ? 1 : -1) * LowAudioHz) != band)
            return "the split transmit frequency is on another band";
        return null;
    }

    /// <summary>
    /// Everything needed before keying, sent with the transmitter still off. 'M' sets both modes and
    /// the guide wants the filter and tuning sent after it, so the receive side is sent again too.
    /// </summary>
    public static List<byte[]> Prepare(RxSettings rx, int transmitHz, TxSettings tx)
    {
        int n = Array.IndexOf(PegasusProtocol.Modes, rx.Mode);
        return
        [
            Encoding.ASCII.GetBytes($"M{n}{n}\r"),
            PegasusProtocol.Filter(rx.FilterHz),
            PegasusProtocol.Tuning(rx.ReceiveHz, rx.Mode, rx.FilterHz),
            Filter,
            Tuning(transmitHz, rx.Mode),
            AccessoryAudio(tx.AudioGain),
            ProcessorOff,
            Power(tx.PowerPercent),
        ];
    }

    /// <summary>
    /// Is this transmit command allowed now? #1 and Q1 only while keyed. VOX (U), the amplifier loop (#3),
    /// the keyer (#6) and switching off the radio's keep-alive (#8) are never allowed: the keep-alive makes
    /// the radio stop transmitting by itself about 2.5 seconds after the app stops talking to it.
    /// </summary>
    public static bool IsAllowed(ReadOnlySpan<byte> cmd, TransmitState state)
    {
        if (cmd.SequenceEqual(KeyUp) || cmd.SequenceEqual(Power(0))) return true;
        if (state == TransmitState.Locked || cmd.Length < 3 || cmd[^1] != 0x0D) return false;
        if (cmd.SequenceEqual(TransmitterOn) || cmd.SequenceEqual(KeyDown)) return state == TransmitState.Keyed;
        return cmd[0] switch
        {
            (byte)'T' => cmd.Length == 8,
            (byte)'P' => cmd.Length == 3,
            (byte)'C' => cmd.SequenceEqual(Filter),
            (byte)'O' => cmd.Length == 4 && cmd[1] == (byte)'1' && cmd[2] <= 15,
            (byte)'Y' => cmd.SequenceEqual(ProcessorOff),
            _ => false,
        };
    }
}

namespace TenTecWebControl.Pegasus;

/// <summary>
/// Everything the Pegasus needs to be told. The radio has no memory of its own,
/// so the app keeps these and sends them all again whenever the radio restarts.
/// </summary>
public sealed record RxSettings
{
    public int FrequencyHz { get; init; } = 14_074_000;
    public string Mode { get; init; } = "USB";
    public int FilterHz { get; init; } = 2400;
    public int Volume { get; init; } = 30;      // %
    public int RfGain { get; init; } = 100;     // %
    public int Agc { get; init; } = 2;          // 1 slow, 2 medium, 3 fast
    public bool NoiseReduction { get; init; }
    public bool AutoNotch { get; init; }
    public int NoiseBlanker { get; init; }      // 0 off, 1-7
    public bool Attenuator { get; init; }
    public int Squelch { get; init; }           // S units, 0 off
    public int StepHz { get; init; } = 100;     // app only, not sent to the radio
    public bool Rit { get; init; }              // receive offset on or off
    public int RitHz { get; init; }             // the offset, kept while RIT is off

    public const int MaxRitHz = 9990;

    /// <summary>
    /// The frequency the receiver is tuned to: the dial frequency plus the RIT offset when RIT is on.
    /// The Pegasus has no RIT command, so the app does it by tuning the receiver.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public int ReceiveHz => Math.Clamp(FrequencyHz + (Rit ? RitHz : 0), PegasusProtocol.MinHz, PegasusProtocol.MaxHz);

    /// <summary>Clamp every value into range, so a bad settings file or request can't send nonsense.</summary>
    public RxSettings Normalised()
    {
        string mode = PegasusProtocol.Modes.Contains(Mode) ? Mode : "USB";
        int filter = PegasusProtocol.Filters.Contains(FilterHz) ? FilterHz : PegasusProtocol.DefaultFilter[mode];
        return this with
        {
            FrequencyHz = Math.Clamp(FrequencyHz, PegasusProtocol.MinHz, PegasusProtocol.MaxHz),
            Mode = mode,
            FilterHz = filter,
            Volume = Math.Clamp(Volume, 0, 100),
            RfGain = Math.Clamp(RfGain, 0, 100),
            Agc = Math.Clamp(Agc, 1, 3),
            NoiseBlanker = Math.Clamp(NoiseBlanker, 0, 7),
            Squelch = Math.Clamp(Squelch, 0, 19),
            RitHz = Math.Clamp(RitHz, -MaxRitHz, MaxRitHz),
            StepHz = StepHz is 10 or 50 or 100 or 500 or 1000 or 2500 or 5000 or 10000 ? StepHz : 100,
        };
    }
}

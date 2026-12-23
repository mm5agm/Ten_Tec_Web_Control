namespace TenTecWebControl.Pegasus;

/// <summary>A ham band: its button name, where it starts the first time, and its edges.</summary>
public sealed record Band(string Name, int StartHz, string Mode, int LowHz, int HighHz);

/// <summary>A frequency, mode and filter, as kept by the band stack and the memories.</summary>
public sealed record Spot(int FrequencyHz, string Mode, int FilterHz);

/// <summary>A memory channel. The Pegasus has no memories, so the app keeps them.</summary>
public sealed record Memory(int Id, string Name, int FrequencyHz, string Mode, int FilterHz);

public static class Bands
{
    public static readonly Band[] All =
    [
        new("160", 1_840_000, "LSB", 1_800_000, 2_000_000),
        new("80", 3_700_000, "LSB", 3_500_000, 4_000_000),
        new("60", 5_357_000, "USB", 5_250_000, 5_450_000),
        new("40", 7_100_000, "LSB", 7_000_000, 7_300_000),
        new("30", 10_120_000, "CW", 10_100_000, 10_150_000),
        new("20", 14_200_000, "USB", 14_000_000, 14_350_000),
        new("17", 18_110_000, "USB", 18_068_000, 18_168_000),
        new("15", 21_200_000, "USB", 21_000_000, 21_450_000),
        new("12", 24_940_000, "USB", 24_890_000, 24_990_000),
        new("10", 28_500_000, "USB", 28_000_000, 29_700_000),
    ];

    public static Band? Find(int hz) => All.FirstOrDefault(b => hz >= b.LowHz && hz <= b.HighHz);

    public static Band? Named(string name) => All.FirstOrDefault(b => b.Name == name);

    /// <summary>Where a band button goes: the band stack's last spot on that band, or the band's start.</summary>
    public static Spot Recall(Band band, IReadOnlyDictionary<string, Spot> stack)
        => stack.TryGetValue(band.Name, out var s) && Find(s.FrequencyHz) == band
            ? s
            : new Spot(band.StartHz, band.Mode, PegasusProtocol.DefaultFilter[band.Mode]);
}

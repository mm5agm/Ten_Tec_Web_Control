using Microsoft.Extensions.Logging.Abstractions;
using TenTecWebControl.Pegasus;
using Xunit;

namespace TenTecWebControl.Tests;

public sealed class BandsAndMemoriesTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "ttwc-test-" + Guid.NewGuid().ToString("N"));

    PegasusRadio NewRadio() => new(new SettingsStore(_dir), NullLogger<PegasusRadio>.Instance);

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    [Fact]
    public void Band_button_goes_to_the_band_start_the_first_time()
    {
        using var radio = NewRadio();
        var s = radio.PickBand("40")!;
        Assert.Equal(7_100_000, s.FrequencyHz);
        Assert.Equal("LSB", s.Mode);
        Assert.Null(radio.PickBand("6"));
    }

    [Fact]
    public void Band_button_returns_to_where_you_were_on_that_band()
    {
        using var radio = NewRadio();
        radio.PickBand("40");
        radio.Update(s => s with { FrequencyHz = 7_030_000 });
        radio.SetMode("CW");
        radio.Update(s => s with { FilterHz = 525 });
        radio.PickBand("20");
        var back = radio.PickBand("40")!;
        Assert.Equal((7_030_000, "CW", 525), (back.FrequencyHz, back.Mode, back.FilterHz));
    }

    [Fact]
    public void Band_stack_and_memories_survive_a_restart()
    {
        using (var radio = NewRadio())
        {
            radio.Update(s => s with { FrequencyHz = 21_074_000 });
            radio.SaveMemory("FT8 15m");
        }   // Dispose writes the settings file
        using var again = NewRadio();
        Assert.Equal(21_074_000, again.PickBand("15")!.FrequencyHz);
        Assert.Equal("FT8 15m", Assert.Single(again.Memories).Name);
    }

    [Fact]
    public void Memories_save_recall_rename_and_delete()
    {
        using var radio = NewRadio();
        radio.Update(s => s with { FrequencyHz = 5_000_000 });
        radio.SetMode("AM");
        var wwv = radio.SaveMemory("  WWV  ")!;
        Assert.Equal("WWV", wwv.Name);
        Assert.Equal((5_000_000, "AM"), (wwv.FrequencyHz, wwv.Mode));

        radio.Update(s => s with { FrequencyHz = 14_074_000 });
        radio.SetMode("USB");
        var blank = radio.SaveMemory("")!;
        Assert.Equal("14.074 USB", blank.Name);
        Assert.NotEqual(wwv.Id, blank.Id);

        var s = radio.RecallMemory(wwv.Id)!;
        Assert.Equal((5_000_000, "AM", wwv.FilterHz), (s.FrequencyHz, s.Mode, s.FilterHz));

        Assert.True(radio.RenameMemory(wwv.Id, "WWV 5 MHz"));
        Assert.Equal("WWV 5 MHz", radio.Memories[0].Name);
        Assert.True(radio.DeleteMemory(wwv.Id));
        Assert.False(radio.DeleteMemory(wwv.Id));
        Assert.Null(radio.RecallMemory(wwv.Id));
        Assert.Single(radio.Memories);
    }

    [Fact]
    public void Vfos_keep_their_own_frequency_mode_and_filter()
    {
        using var radio = NewRadio();
        radio.PickBand("20");
        radio.CopyVfo();
        var b = radio.SelectVfo("B")!;
        Assert.Equal((14_200_000, "USB"), (b.FrequencyHz, b.Mode));

        radio.Update(s => s with { FrequencyHz = 7_030_000, Volume = 44 });
        radio.SetMode("CW");
        radio.Update(s => s with { FilterHz = 525 });

        var a = radio.SelectVfo("A")!;
        Assert.Equal((14_200_000, "USB", 2400), (a.FrequencyHz, a.Mode, a.FilterHz));
        Assert.Equal(44, a.Volume);     // shared by both VFOs
        b = radio.SelectVfo("B")!;
        Assert.Equal((7_030_000, "CW", 525), (b.FrequencyHz, b.Mode, b.FilterHz));
    }

    [Fact]
    public void Choosing_the_vfo_in_use_or_a_wrong_name_changes_nothing()
    {
        using var radio = NewRadio();
        radio.SelectVfo("B");
        radio.Update(s => s with { FrequencyHz = 10_120_000 });
        Assert.Equal(10_120_000, radio.SelectVfo("B")!.FrequencyHz);
        Assert.Null(radio.SelectVfo("C"));
        Assert.Null(radio.SelectVfo(null));
        Assert.Equal(10_120_000, radio.Settings.FrequencyHz);
    }

    [Fact]
    public void Vfos_survive_a_restart()
    {
        using (var radio = NewRadio())
        {
            radio.Update(s => s with { FrequencyHz = 14_100_000 });
            radio.SelectVfo("B");
            radio.Update(s => s with { FrequencyHz = 3_700_000 });
        }
        using var again = NewRadio();
        Assert.Equal(3_700_000, again.Settings.FrequencyHz);
        Assert.Equal(3_700_000, again.SelectVfo("B")!.FrequencyHz);    // B is still the one in use
        Assert.Equal(14_100_000, again.SelectVfo("A")!.FrequencyHz);
    }

    [Fact]
    public void Memory_names_are_cut_to_24_characters()
        => Assert.Equal(24, PegasusRadio.CleanName(new string('x', 40), new RxSettings()).Length);

    [Fact]
    public void Memory_list_has_a_limit()
    {
        using var radio = NewRadio();
        for (int i = 0; i < PegasusRadio.MaxMemories; i++) Assert.NotNull(radio.SaveMemory("m" + i));
        Assert.Null(radio.SaveMemory("one too many"));
    }
}

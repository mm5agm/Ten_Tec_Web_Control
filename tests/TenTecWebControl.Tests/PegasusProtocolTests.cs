using System.Text;
using TenTecWebControl.Pegasus;
using Xunit;

namespace TenTecWebControl.Tests;

public class PegasusProtocolTests
{
    // Expected bytes worked out with the tuning() function from Rick W2JAZ's v0.5S pegasus.py,
    // which tunes correctly on his 550.
    [Theory]
    [InlineData(14074000, "USB", 2400, "4e5c4d2331643e0d")]
    [InlineData(7030000, "CW", 525, "4e514b03ff60a40d")]
    [InlineData(3700000, "LSB", 2700, "4e4c162eec65d70d")]
    [InlineData(14057540, "CW", 3300, "4e5c451c946f700d")]
    [InlineData(198000, "AM", 6000, "4e469e255377700d")]
    [InlineData(29600000, "FM", 8000, "4e748f1aa9821a0d")]
    [InlineData(100000, "AM", 6000, "4e46771aa977700d")]
    [InlineData(10001500, "USB", 1050, "4e55f014cb5d0b0d")]
    public void Tuning_matches_Ricks_program(int hz, string mode, int filter, string hex)
        => Assert.Equal(hex, Convert.ToHexStringLower(PegasusProtocol.Tuning(hz, mode, filter)));

    [Fact]
    public void Tuning_refuses_out_of_range()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => PegasusProtocol.Tuning(99_999, "USB", 2400));
        Assert.Throws<ArgumentOutOfRangeException>(() => PegasusProtocol.Tuning(30_000_001, "USB", 2400));
        Assert.Throws<ArgumentException>(() => PegasusProtocol.Tuning(14_000_000, "USB", 2401));
    }

    [Fact]
    public void All_settings_match_Ricks_order_and_bytes()
    {
        var s = new RxSettings { FrequencyHz = 14074000, Mode = "USB", FilterHz = 2400, Volume = 30, RfGain = 100, Agc = 2, NoiseBlanker = 0 };
        var cmds = PegasusProtocol.AllSettings(s);
        Assert.Equal("#0\r", Encoding.ASCII.GetString(cmds[0]));
        Assert.Contains(cmds, c => c.SequenceEqual("M11\r"u8.ToArray()));
        Assert.Contains(cmds, c => c.SequenceEqual(new byte[] { (byte)'W', 14, 13 }));
        Assert.Contains(cmds, c => c.SequenceEqual(new byte[] { (byte)'A', 0, 13 }));   // 100 % RF gain = no attenuation
        Assert.Contains(cmds, c => c.SequenceEqual(new byte[] { (byte)'V', 121, 13 }));
        Assert.Equal((byte)'V', cmds[^1][0]);  // volume last (guide p9)
        Assert.All(cmds, c => Assert.True(PegasusProtocol.IsAllowed(c, monitorMode: false)));
    }

    [Theory]
    [InlineData(-5, 0)]
    [InlineData(0, 0)]       // silent
    [InlineData(1, 66)]
    [InlineData(7, 77)]      // what used to need 30 %, where it was first heard
    [InlineData(50, 160)]
    [InlineData(100, 255)]   // full
    [InlineData(200, 255)]
    public void Volume_comes_in_near_the_bottom_of_the_slider(int percent, int sent) =>
        Assert.Equal(new byte[] { (byte)'V', (byte)sent, 13 }, PegasusProtocol.Volume(percent));

    [Fact]
    public void Volume_never_goes_down_as_the_slider_goes_up()
    {
        for (int p = 1; p <= 100; p++)
            Assert.True(PegasusProtocol.Volume(p)[1] > PegasusProtocol.Volume(p - 1)[1], $"{p} %");
    }

    [Fact]
    public void Changes_sends_only_what_changed_and_retunes_on_mode_change()
    {
        var a = new RxSettings();
        Assert.Empty(PegasusProtocol.Changes(a, a));
        var vol = PegasusProtocol.Changes(a, a with { Volume = 50 });
        Assert.Single(vol);
        var mode = PegasusProtocol.Changes(a, a with { Mode = "LSB" });
        Assert.Contains(mode, c => c[0] == (byte)'M');
        Assert.Contains(mode, c => c[0] == (byte)'N');
    }

    [Fact]
    public void Rit_moves_only_the_receive_tuning()
    {
        var a = new RxSettings { RitHz = 250 };
        Assert.Equal(a.FrequencyHz, a.ReceiveHz);                    // off: the offset is kept but not used
        Assert.Empty(PegasusProtocol.Changes(new RxSettings(), a));

        var on = a with { Rit = true };
        var sent = Assert.Single(PegasusProtocol.Changes(a, on));
        Assert.Equal(PegasusProtocol.Tuning(a.FrequencyHz + 250, "USB", 2400), sent);
        Assert.True(PegasusProtocol.IsAllowed(sent, monitorMode: false));
        Assert.Equal(a.FrequencyHz, on.FrequencyHz);
        Assert.Equal(a.FrequencyHz - 250, (on with { RitHz = -250 }).ReceiveHz);
    }

    [Fact]
    public void Rit_stays_inside_its_limit_and_the_radios_range()
    {
        Assert.Equal(9990, new RxSettings { RitHz = 50_000 }.Normalised().RitHz);
        Assert.Equal(-9990, new RxSettings { RitHz = -50_000 }.Normalised().RitHz);
        Assert.Equal(30_000_000, new RxSettings { FrequencyHz = 30_000_000, Rit = true, RitHz = 500 }.ReceiveHz);
        Assert.Equal(100_000, new RxSettings { FrequencyHz = 100_000, Rit = true, RitHz = -500 }.ReceiveHz);
    }

    [Theory]
    [InlineData("#1\r")]   // transmitter on
    [InlineData("Q1\r")]   // key down
    [InlineData("U1\r")]   // VOX on
    [InlineData("#8\r")]   // keep-alive off
    [InlineData("#3\r")]   // amplifier loop on
    [InlineData("P1\r")]   // in radio mode P is output power
    [InlineData("C\u000d\r")]
    [InlineData("?F\r")]
    public void Guard_refuses_transmit_commands_in_radio_mode(string cmd)
        => Assert.False(PegasusProtocol.IsAllowed(Encoding.Latin1.GetBytes(cmd), monitorMode: false));

    [Fact]
    public void Guard_refuses_binary_transmit_packets()
    {
        Assert.False(PegasusProtocol.IsAllowed(new byte[] { (byte)'T', 1, 2, 3, 4, 5, 6, 13 }, false));
        Assert.False(PegasusProtocol.IsAllowed(new byte[] { (byte)'P', 22, 13 }, false));
    }

    [Fact]
    public void Monitor_mode_allows_only_P1_and_XX()
    {
        Assert.True(PegasusProtocol.IsAllowed("P1\r"u8, monitorMode: true));
        Assert.True(PegasusProtocol.IsAllowed("XX\r"u8, monitorMode: true));
        Assert.False(PegasusProtocol.IsAllowed("?S\r"u8, monitorMode: true));
        Assert.False(PegasusProtocol.IsAllowed("#0\r"u8, monitorMode: true));
    }
}

public class PegasusDecoderTests
{
    [Fact]
    public void Splits_meter_version_and_start_messages_across_reads()
    {
        var d = new PegasusDecoder();
        Assert.Empty(d.Feed(" DSP ST"u8));
        var e = d.Feed("ART\rVER 1201\rS0480\r"u8);
        Assert.Equal([PegasusEventKind.DspStart, PegasusEventKind.Version, PegasusEventKind.Meter], e.Select(x => x.Kind));
        Assert.Equal("VER 1201", e[1].Text);
        Assert.Equal(0x0480, e[2].Value);
        Assert.Equal(4.5, PegasusProtocol.SUnits(e[2].Value));
    }

    [Fact]
    public void Knob_message_with_a_CR_byte_in_its_data_is_cut_by_length()
    {
        var d = new PegasusDecoder();
        var e = d.Feed(new byte[] { (byte)'!', 0x00, 0x0D, 0x00, 0x0D, (byte)'U', (byte)'5', 0x0D });
        Assert.Equal(PegasusEventKind.Encoder, e[0].Kind);
        Assert.Equal(13, e[0].Value);
        Assert.Equal(PegasusEventKind.Key, e[1].Kind);
        Assert.Equal('5', e[1].Value);
    }

    [Fact]
    public void Negative_knob_steps()
    {
        var e = new PegasusDecoder().Feed(new byte[] { (byte)'!', 0xFF, 0xFD, 0x00, 0x0D });
        Assert.Equal(-3, e[0].Value);
    }

    [Fact]
    public void Transmit_report_is_flagged()
    {
        var e = new PegasusDecoder().Feed(new byte[] { (byte)'T', 10, 20, 0x0D });
        Assert.Equal(PegasusEventKind.TransmitReport, e[0].Kind);
    }

    [Fact]
    public void Rejection_is_reported()
        => Assert.Equal(PegasusEventKind.Rejected, new PegasusDecoder().Feed("Z\r"u8)[0].Kind);
}

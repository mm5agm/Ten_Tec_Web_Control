using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using TenTecWebControl.Pegasus;
using TenTecWebControl.Rigctld;
using Xunit;

namespace TenTecWebControl.Tests;

public class PegasusTransmitTests
{
    [Fact]
    public void Tuning_matches_the_CW_command_proved_on_a_real_550()
        => Assert.Equal("545c460a7307770d", Convert.ToHexStringLower(PegasusTransmit.TuningBytes(14057540 - 1250 - 1500 + 700, 700)));

    [Fact]
    public void Filter_and_power_and_audio_bytes()
    {
        Assert.Equal(new byte[] { (byte)'C', 14, 13 }, PegasusTransmit.Filter);
        Assert.Equal(new byte[] { (byte)'P', 255, 13 }, PegasusTransmit.Power(100));
        Assert.Equal(new byte[] { (byte)'P', 0, 13 }, PegasusTransmit.Power(-5));
        Assert.Equal(new byte[] { (byte)'O', (byte)'1', 15, 13 }, PegasusTransmit.AccessoryAudio(99));
    }

    [Fact]
    public void Nothing_that_transmits_is_allowed_while_locked_and_keying_only_while_keyed()
    {
        var setup = PegasusTransmit.Prepare(new RxSettings { FrequencyHz = 14074000, Mode = "USB", FilterHz = 3000 }, 14074000, new());
        byte[][] keying = [PegasusTransmit.TransmitterOn, PegasusTransmit.KeyDown];
        foreach (var c in keying)
        {
            Assert.False(PegasusProtocol.IsAllowed(c, false));
            Assert.False(PegasusProtocol.IsAllowed(c, false, TransmitState.Unlocked));
            Assert.True(PegasusProtocol.IsAllowed(c, false, TransmitState.Keyed));
        }
        Assert.All(setup, c => Assert.True(PegasusProtocol.IsAllowed(c, false, TransmitState.Unlocked)));
        Assert.False(PegasusProtocol.IsAllowed(PegasusTransmit.Power(10), false));
        Assert.False(PegasusProtocol.IsAllowed(PegasusTransmit.Tuning(14074000, "USB"), false));
        Assert.True(PegasusProtocol.IsAllowed(PegasusTransmit.KeyUp, false));
    }

    [Theory]
    [InlineData("#3\r")]
    [InlineData("#6\r")]
    [InlineData("#8\r")]
    [InlineData("U1\r")]
    [InlineData("O0\u0007\r")]
    public void Never_allowed(string cmd)
        => Assert.False(PegasusProtocol.IsAllowed(Encoding.Latin1.GetBytes(cmd), false, TransmitState.Keyed));

    [Theory]
    [InlineData(14074000, 14074000, "USB", true)]
    [InlineData(14074000, 14073500, "USB", true)]
    [InlineData(14348000, 14348000, "USB", false)]      // the audio would be above the band
    [InlineData(7000000, 7000000, "LSB", false)]        // and here below it
    [InlineData(10000000, 10000000, "USB", false)]
    [InlineData(14074000, 7074000, "USB", false)]       // split on another band
    [InlineData(14074000, 14074000, "CW", false)]
    [InlineData(29600000, 29600000, "FM", false)]
    public void Whole_signal_must_be_inside_one_band(int hz, int dial, string mode, bool ok)
        => Assert.Equal(ok, PegasusTransmit.WhyNot(hz, dial, mode) is null);

    [Theory]
    [InlineData("540d010d", 13, 1)]         // 13 W is the same byte as the end of a reply
    [InlineData("5432000d", 50, 0)]
    [InlineData("54303530320d", 5, 2)]      // the same as text
    public void Transmit_reports(string hex, int forward, int reflected)
    {
        var decoder = new PegasusDecoder();
        var bytes = Convert.FromHexString(hex);
        var events = bytes.SelectMany(b => decoder.Feed([b]).ToList()).ToList();
        var e = Assert.Single(events);
        Assert.Equal((PegasusEventKind.TransmitReport, forward, reflected), (e.Kind, e.Value, e.Extra));
    }
}

/// <summary>The radio class with the simulated Pegasus. Nothing here opens a serial port.</summary>
public sealed class TransmitWithSimulatorTests : IDisposable
{
    readonly string _dir = Path.Combine(Path.GetTempPath(), "ttwc-test-" + Guid.NewGuid().ToString("N"));
    readonly List<PegasusRadio> _radios = [];

    PegasusRadio Connected(double limitSeconds = 180)
    {
        var r = new PegasusRadio(new SettingsStore(_dir), NullLogger<PegasusRadio>.Instance) { TransmitLimitInUse = TimeSpan.FromSeconds(limitSeconds) };
        _radios.Add(r);
        r.Update(s => s with { FrequencyHz = 14074000, Mode = "USB", FilterHz = 3000 });
        r.Connect(PegasusRadio.SimulatorPort);
        Until(() => Snap(r).Contains("\"stage\":\"Radio\""));
        return r;
    }

    static string Snap(PegasusRadio r) => System.Text.Json.JsonSerializer.Serialize(r.Snapshot());

    static void Until(Func<bool> done, double seconds = 8)
    {
        var end = DateTime.UtcNow.AddSeconds(seconds);
        while (!done()) { Assert.True(DateTime.UtcNow < end, "timed out"); Thread.Sleep(20); }
    }

    static List<string> Sent(PegasusRadio r) => r.Simulator!.Received.Select(b => Encoding.Latin1.GetString(b).TrimEnd('\r')).ToList();

    public void Dispose()
    {
        foreach (var r in _radios) r.Dispose();
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    [Fact]
    public void Locked_refuses_and_sends_nothing_that_transmits()
    {
        var r = Connected();
        Assert.Contains("locked", r.Key("a"));
        Thread.Sleep(200);
        Assert.DoesNotContain(Sent(r), c => c is "#1" or "Q1" || (c != "P1" && c[0] is 'P' or 'T' or 'O'));
        Assert.False(r.Simulator!.Transmitting);
    }

    [Fact]
    public void Keys_and_releases_in_order_after_a_frequency_change()
    {
        var r = Connected();
        Assert.Null(r.Unlock());
        for (int i = 0; i < 5; i++)
        {
            int hz = 14075000 + i * 1000;
            r.Update(s => s with { FrequencyHz = hz });
            Assert.Null(r.Key("a"));
            Assert.True(r.Simulator!.Transmitting);
            var sent = Sent(r);
            int on = sent.LastIndexOf("#1"), key = sent.LastIndexOf("Q1");
            Assert.Equal(on + 1, key);
            // The transmitter was tuned to the new frequency before it was keyed.
            string tuned = Encoding.Latin1.GetString(PegasusTransmit.Tuning(hz, "USB"))[..^1];
            Assert.Equal(tuned, sent.Take(on).Last(c => c[0] == 'T'));
            r.Unkey();
            Assert.False(r.Simulator.Transmitting);
            sent = Sent(r);
            Assert.True(sent.IndexOf("Q0", key) < sent.IndexOf("#0", key));
        }
    }

    [Fact]
    public void Tuning_while_transmitting_waits_until_it_ends()
    {
        var r = Connected();
        r.Unlock();
        Assert.Null(r.Key("a"));
        int n = Sent(r).Count;
        r.Update(s => s with { FrequencyHz = 14080000 });
        Thread.Sleep(300);
        Assert.DoesNotContain(Sent(r).Skip(n), c => c[0] is 'N' or 'T');
        r.Unkey();
        Until(() => Sent(r).Skip(n).Any(c => c[0] == 'N'));
    }

    [Fact]
    public void Time_limit_stops_it_and_does_not_key_again()
    {
        var r = Connected(limitSeconds: 0.6);
        r.Unlock();
        Assert.Null(r.Key("a"));
        Until(() => !r.Transmitting, 3);
        Thread.Sleep(300);
        Assert.False(r.Simulator!.Transmitting);
        Assert.Single(Sent(r), c => c == "Q1");
    }

    [Fact]
    public void Stop_locks()
    {
        var r = Connected();
        r.Unlock();
        Assert.Null(r.Key("a"));
        r.Lock("test");
        Until(() => !r.Simulator!.Transmitting, 2);
        Assert.Contains("locked", r.Key("a"));
    }

    [Fact]
    public void Only_the_program_that_keyed_it_releases_it_by_disconnecting()
    {
        var r = Connected();
        r.Unlock();
        Assert.Null(r.Key("a"));
        r.UnkeyIfOwner("b");
        Assert.True(r.Transmitting);
        r.UnkeyIfOwner("a");
        Assert.False(r.Simulator!.Transmitting);
    }

    [Fact]
    public void Silent_radio_locks()
    {
        var r = Connected();
        r.Unlock();
        Assert.Null(r.Key("a"));
        r.Simulator!.Silent = true;
        Until(() => !r.Transmitting, 4);
        Assert.Equal("Q0", Sent(r).Last(c => c[0] == 'Q'));
        Until(() => Snap(r).Contains("\"unlocked\":false"), 2);
    }

    [Fact]
    public void Radio_that_does_not_transmit_when_told_locks()
    {
        var r = Connected();
        r.Unlock();
        r.Simulator!.RefusesToTransmit = true;
        r.Key("a");
        Until(() => Snap(r).Contains("\"unlocked\":false"), 5);
        Assert.False(r.Transmitting);
    }

    [Fact]
    public void Radio_restart_locks()
    {
        var r = Connected();
        r.Unlock();
        Assert.Null(r.Key("a"));
        r.SimulatePowerCycle();
        Until(() => !r.Transmitting && Snap(r).Contains("\"unlocked\":false"));
        Assert.False(r.Simulator!.Transmitting);
    }

    [Fact]
    public void Disconnect_releases_and_the_lock_is_on_next_time()
    {
        var r = Connected();
        r.UpdateTransmit(t => t with { PowerPercent = 33 });
        r.Unlock();
        Assert.Null(r.Key("a"));
        var sim = r.Simulator!;
        r.Disconnect();
        Assert.False(sim.Transmitting);
        r.Dispose();
        var next = Connected();
        Assert.Equal(33, next.Transmit.PowerPercent);
        Assert.Contains("locked", next.Key("a"));
    }

    // ---- The CAT port's commands ----

    static string Ask(RigctldSession s, string line) => RigctldProtocol.Answer(line, s.Command);

    [Fact]
    public void WSJTX_style_session()
    {
        var r = Connected();
        var s = new RigctldSession(r, "w");
        Assert.Equal("RPRT 0", Ask(s, "F 7074000.000000"));
        Assert.Equal("7074000", Ask(s, "f"));
        Assert.Equal("RPRT 0", Ask(s, "M PKTUSB -1"));
        Assert.Equal("PKTUSB\n3000", Ask(s, "m"));
        Assert.Equal("USB", r.Settings.Mode);
        Assert.Equal("RPRT -9", Ask(s, "T 1"));         // locked
        Assert.Equal("0", Ask(s, "t"));

        r.Unlock();
        Assert.Equal("RPRT 0", Ask(s, "S 1 VFOB"));
        Assert.Equal("RPRT 0", Ask(s, "I 7074500.000000"));
        Assert.Equal("1\nVFOB", Ask(s, "s"));
        Assert.Equal("7074500", Ask(s, "i"));
        Assert.Equal("RPRT 0", Ask(s, "T 3"));
        Assert.Equal("1", Ask(s, "t"));
        Assert.Equal(Encoding.Latin1.GetString(PegasusTransmit.Tuning(7074500, "USB"))[..^1], Sent(r).Last(c => c[0] == 'T'));
        s.Close();                                      // WSJT-X closed while transmitting
        Assert.False(r.Simulator!.Transmitting);
        Assert.Null(r.SplitHz);
    }

    [Fact]
    public void Hamlib_selects_VFO_B_to_set_the_split_frequency()
    {
        var r = Connected();
        var s = new RigctldSession(r, "w");
        Ask(s, "S 1 VFOB");
        foreach (var set in new[] { "I 14075000", "F 14076000" })
        {
            Assert.Equal("RPRT 0", Ask(s, "V VFOB"));
            Assert.Equal("VFOB", Ask(s, "v"));
            Assert.Equal("RPRT 0", Ask(s, set));
            Assert.Equal(set[2..], Ask(s, "f"));
            Assert.Equal("RPRT 0", Ask(s, "V VFOA"));
            Assert.Equal("14074000", Ask(s, "f"));
        }
        Assert.Equal(14074000, r.Settings.FrequencyHz);
        Assert.Equal("RPRT 0", Ask(s, "S 0 VFOA"));
        Assert.Null(r.SplitHz);
    }

    [Fact]
    public void Data_mode_is_not_put_back_after_the_operator_tunes_away()
    {
        var r = Connected();
        var s = new RigctldSession(r, "w");
        Ask(s, "F 14074000");
        Ask(s, "M PKTUSB 0");
        r.Update(x => x with { FrequencyHz = 14020000 });
        r.SetMode("CW");
        Assert.Equal("RPRT 0", Ask(s, "M PKTUSB 0"));
        Assert.Equal("CW", r.Settings.Mode);
        Ask(s, "F 14074000");
        Ask(s, "M PKTUSB 0");
        Assert.Equal("USB", r.Settings.Mode);
    }

    [Theory]
    [InlineData("F 99", "RPRT -1")]
    [InlineData("F 50000000", "RPRT -1")]
    [InlineData("F NaN", "RPRT -1")]
    [InlineData("M RTTY 0", "RPRT -1")]
    [InlineData("T x", "RPRT -1")]
    [InlineData("\\get_powerstat", "1")]
    [InlineData("\\chk_vfo", "0")]
    [InlineData("V ?", "VFOA VFOB \nRPRT 0")]
    [InlineData("F VFOB 14075000", "RPRT -1")]     // split is off
    [InlineData("+f", "get_freq:\nFrequency: 14074000\nRPRT 0")]
    [InlineData(";\\get_vfo_info VFOA", "get_vfo_info: VFOA;Freq: 14074000;Mode: USB;Width: 3000;Split: 0;SatMode: 0;RPRT 0")]
    [InlineData("F VFOA 14074000", "RPRT 0")]
    [InlineData("\\no_such_thing", "RPRT -11")]
    public void Replies(string line, string reply)
    {
        var r = new PegasusRadio(new SettingsStore(_dir), NullLogger<PegasusRadio>.Instance);
        _radios.Add(r);
        r.Update(x => x with { FrequencyHz = 14074000, Mode = "USB", FilterHz = 3000 });
        Assert.Equal(reply, Ask(new RigctldSession(r, "x"), line));
    }

    [Fact]
    public void A_command_split_over_two_reads_is_one_command()
    {
        var pending = new StringBuilder();
        Assert.Empty(RigctldProtocol.TakeLines(pending, "F 1407"));
        Assert.Equal(["F 14074000", "f"], RigctldProtocol.TakeLines(pending, "4000\r\nf\nT"));
        Assert.Equal("T", pending.ToString());
    }

    [Fact]
    public void Only_this_PC_may_connect_unless_allowed()
    {
        Assert.True(RigctldServer.MayConnect(System.Net.IPAddress.Loopback, false));
        Assert.False(RigctldServer.MayConnect(System.Net.IPAddress.Parse("192.0.2.7"), false));
        Assert.True(RigctldServer.MayConnect(System.Net.IPAddress.Parse("192.0.2.7"), true));
        Assert.False(RigctldServer.MayConnect(null, false));
    }
}

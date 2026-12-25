using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace TenTecWebControl.Pegasus;

public enum PegasusEventKind { Meter, Version, DspStart, RadioStart, Encoder, Key, Rejected, TransmitReport, Unknown }

public readonly record struct PegasusEvent(PegasusEventKind Kind, int Value = 0, int Extra = 0, string Text = "");

/// <summary>
/// Splits what the radio sends into messages. The 302 knob ('!') and keypad ('U')
/// messages are binary and can contain a CR byte in their data, so they are cut by
/// length, not at the first CR. Partial messages are kept until the rest arrives.
/// </summary>
public sealed partial class PegasusDecoder
{
    readonly List<byte> _buf = [];

    public bool HasPartial => _buf.Count > 0;

    public List<PegasusEvent> Feed(ReadOnlySpan<byte> data)
    {
        _buf.AddRange(data.ToArray());
        var events = new List<PegasusEvent>();
        while (_buf.Count > 0)
        {
            byte first = _buf[0];

            int fixedSize = first switch { (byte)'!' => 5, (byte)'U' => 3, _ => 0 };
            if (fixedSize > 0)
            {
                if (_buf.Count < fixedSize) break;
                if (_buf[fixedSize - 1] == 0x0D)
                {
                    if (first == (byte)'!')
                        events.Add(new(PegasusEventKind.Encoder, (short)((_buf[1] << 8) | _buf[2]), _buf[3]));
                    else
                        events.Add(new(PegasusEventKind.Key, _buf[1]));
                    _buf.RemoveRange(0, fixedSize);
                    continue;
                }
                // Not the expected shape: fall through and treat it as a text line.
            }

            // A transmit report: 'T', forward watts, reflected watts, CR. 13 W is a CR byte, so wait for all four.
            if (first == (byte)'T' && _buf.Count < 4) break;
            if (first == (byte)'T' && _buf[3] == 0x0D)
            {
                events.Add(new(PegasusEventKind.TransmitReport, _buf[1], _buf[2]));
                _buf.RemoveRange(0, 4);
                continue;
            }

            int end = _buf.IndexOf(0x0D);
            if (end < 0)
            {
                if (_buf.Count > 512)
                {
                    events.Add(new(PegasusEventKind.Unknown, Text: Printable(_buf.ToArray())));
                    _buf.Clear();
                }
                break;
            }
            byte[] line = _buf.GetRange(0, end).ToArray();
            _buf.RemoveRange(0, end + 1);
            if (line.Length == 0) continue;
            events.Add(Line(line));
        }
        return events;
    }

    static PegasusEvent Line(byte[] line)
    {
        string text = Encoding.ASCII.GetString(line);
        if (SignalReport().IsMatch(text))
            return new(PegasusEventKind.Meter, int.Parse(text.AsSpan(1), NumberStyles.HexNumber));
        if (text.Contains("DSP START")) return new(PegasusEventKind.DspStart);
        if (text.Contains("RADIO START")) return new(PegasusEventKind.RadioStart);
        var v = VersionReport().Match(text);
        if (v.Success) return new(PegasusEventKind.Version, Text: v.Value.Trim());
        if (text == "Z") return new(PegasusEventKind.Rejected);
        if (TransmitReport().IsMatch(text))     // Rick's program also accepts this form: four hex digits
            return new(PegasusEventKind.TransmitReport, int.Parse(text.AsSpan(1, 2), NumberStyles.HexNumber), int.Parse(text.AsSpan(3), NumberStyles.HexNumber));
        if (text.StartsWith('T')) return new(PegasusEventKind.TransmitReport, Text: Printable(line));
        return new(PegasusEventKind.Unknown, Text: Printable(line));
    }

    public static string Printable(byte[] bytes)
    {
        var sb = new StringBuilder();
        foreach (byte b in bytes)
            sb.Append(b is >= 0x20 and < 0x7F ? ((char)b).ToString() : $"<{b:X2}>");
        return sb.ToString();
    }

    [GeneratedRegex("^S[0-9A-Fa-f]{4}$")]
    private static partial Regex SignalReport();

    [GeneratedRegex("^T[0-9A-Fa-f]{4}$")]
    private static partial Regex TransmitReport();

    [GeneratedRegex(@"VER\s*[0-9]+")]
    private static partial Regex VersionReport();
}

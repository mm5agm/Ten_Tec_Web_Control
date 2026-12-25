using System.Text;

namespace TenTecWebControl.Rigctld;

/// <summary>
/// The text protocol of Hamlib's rigctld, as Yaesu Web Control speaks it to WSJT-X and loggers:
/// one command a line, in the short ("F 14074000") or long ("\set_freq 14074000") form, with an
/// optional VFO first and an optional extended-reply prefix (Log4OM uses that).
/// </summary>
public static class RigctldProtocol
{
    const string ExtendedPrefixes = "+;|,";

    // Hamlib's one-letter commands (rigctl_parse.c), case-sensitive.
    static readonly Dictionary<char, string> ShortNames = new()
    {
        ['f'] = "get_freq",       ['F'] = "set_freq",
        ['m'] = "get_mode",       ['M'] = "set_mode",
        ['v'] = "get_vfo",        ['V'] = "set_vfo",
        ['t'] = "get_ptt",        ['T'] = "set_ptt",
        ['s'] = "get_split_vfo",  ['S'] = "set_split_vfo",
        ['i'] = "get_split_freq", ['I'] = "set_split_freq",
        ['x'] = "get_split_mode", ['X'] = "set_split_mode",
        ['j'] = "get_rit",        ['J'] = "set_rit",
        ['z'] = "get_xit",        ['Z'] = "set_xit",
        ['l'] = "get_level",      ['L'] = "set_level",
        ['_'] = "get_info",
        ['q'] = "quit",           ['Q'] = "quit",
    };

    // The labels Hamlib 4.6 puts on each value in an extended reply.
    static readonly Dictionary<string, string[]> ReplyLabels = new()
    {
        ["get_freq"]       = ["Frequency"],
        ["get_mode"]       = ["Mode", "Passband"],
        ["get_vfo"]        = ["VFO"],
        ["get_ptt"]        = ["PTT"],
        ["get_split_vfo"]  = ["Split", "TX VFO"],
        ["get_split_freq"] = ["TX Frequency"],
        ["get_split_mode"] = ["TX Mode", "TX Passband"],
        ["get_rit"]        = ["RIT"],
        ["get_xit"]        = ["XIT"],
        ["get_vfo_info"]   = ["Freq", "Mode", "Width", "Split", "SatMode"],
        ["get_powerstat"]  = ["Power Status"],
        ["get_lock_mode"]  = ["Locked"],
        ["get_info"]       = ["Info"],
    };

    static readonly HashSet<string> VfoNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "VFOA", "VFOB", "VFOC", "currVFO", "VFO", "MEM", "Main", "Sub",
        "MainA", "MainB", "SubA", "SubB", "TX", "RX",
    };

    public static bool IsVfoB(string? vfo) => vfo is not null &&
        (vfo.Equals("VFOB", StringComparison.OrdinalIgnoreCase) || vfo.StartsWith("Sub", StringComparison.OrdinalIgnoreCase));

    /// <summary>Adds what was read to pending and returns the complete lines. One command can arrive in two reads.</summary>
    public static List<string> TakeLines(StringBuilder pending, string chunk)
    {
        pending.Append(chunk);
        string text = pending.ToString();
        int end = text.LastIndexOf('\n');
        if (end < 0)
        {
            if (pending.Length > 4096) pending.Clear();     // a program that never sends a newline
            return [];
        }
        pending.Clear().Append(text, end + 1, text.Length - end - 1);
        return [.. text[..end].Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];
    }

    /// <summary>One line from a program to its reply. plain gets the long name, the arguments and the VFO, or null.</summary>
    public static string Answer(string line, Func<string, string[], string?, string> plain)
    {
        char? sep = null;
        if (line.Length > 0 && ExtendedPrefixes.Contains(line[0]))
        {
            sep = line[0] == '+' ? '\n' : line[0];
            line = line[1..].TrimStart();
        }
        if (line.StartsWith('\\')) line = line[1..];

        var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0) return "RPRT 0";
        string? name = parts[0].Length == 1 ? ShortNames.GetValueOrDefault(parts[0][0]) : parts[0].ToLowerInvariant();
        if (name is null) return "RPRT -1";
        if (name == "quit") return "RPRT 0";

        // In VFO mode every command but set_vfo carries the VFO first, as in "F VFOA 14074000".
        var args = parts[1..];
        string? vfo = null;
        if (name is not ("set_vfo" or "get_vfo_info") && args.Length > 0 && VfoNames.Contains(args[0]))
            (vfo, args) = (args[0], args[1..]);

        string reply = plain(name, args, vfo);
        return sep is char c ? Extended(name, parts[1..], reply, c) : reply;
    }

    static string Extended(string name, string[] args, string reply, char sep)
    {
        string head = args.Length > 0 ? $"{name}: {string.Join(' ', args)}" : $"{name}:";
        var lines = reply.Split('\n').ToList();
        string status = "RPRT 0";
        if (lines[^1].StartsWith("RPRT"))
        {
            status = lines[^1];
            lines.RemoveAt(lines.Count - 1);
        }
        // Hamlib's own quirk, which programs rely on: the VFO list from "V ?" is followed by a newline, not sep.
        if (name == "set_vfo" && lines.Count > 0) return $"{head}{sep}{string.Join(sep, lines)}\n{status}";

        var labels = ReplyLabels.GetValueOrDefault(name) ?? [];
        return string.Join(sep, [head, .. lines.Select((v, i) => i < labels.Length ? $"{labels[i]}: {v}" : v), status]);
    }
}

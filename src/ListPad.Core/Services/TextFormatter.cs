namespace ListPad.Core.Services;

/// <summary>One run of text sharing a single set of inline styles.</summary>
public sealed record FormattedRun(string Text, bool Bold = false, bool Italic = false, bool Underline = false);

/// <summary>One formatted line: a heading level (0 = body text), a bullet
/// flag, and the inline runs that make up the line's content.</summary>
public sealed record FormattedLine(IReadOnlyList<FormattedRun> Runs, int HeadingLevel = 0, bool IsBullet = false)
{
    public string PlainText => string.Concat(Runs.Select(r => r.Text));
}

/// <summary>
/// Formats the lightweight markup used by Leafpad-style notes, implemented
/// from the public feature description: `#` heading prefixes, `**bold**`,
/// `*italic*`, `++underline++`, and `•` bullet lines. Pure logic — the shell
/// only renders the result, so read mode is fully testable here.
/// </summary>
public static class TextFormatter
{
    public static IReadOnlyList<FormattedLine> Format(string? text)
    {
        var lines = new List<FormattedLine>();
        if (string.IsNullOrEmpty(text)) return lines;
        foreach (var raw in text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
            lines.Add(FormatLine(raw));
        return lines;
    }

    private static FormattedLine FormatLine(string raw)
    {
        var line = raw.Trim();
        var heading = 0;
        while (heading < line.Length && line[heading] == '#') heading++;
        if (heading > 0 && (line.Length == heading || line[heading] == ' '))
            return new FormattedLine(ParseInline(line[heading..].Trim()), HeadingLevel: heading);
        if (line.StartsWith('•'))
            return new FormattedLine(ParseInline(line[1..].Trim()), IsBullet: true);
        if (line.StartsWith("- ", StringComparison.Ordinal))
            return new FormattedLine(ParseInline(line[2..].Trim()), IsBullet: true);
        return new FormattedLine(ParseInline(line));
    }

    // Toggle-based inline parser: `**` toggles bold, `++` toggles underline,
    // a single `*` toggles italic. Markers are consumed; an unclosed marker
    // simply styles the rest of the line.
    private static IReadOnlyList<FormattedRun> ParseInline(string text)
    {
        var runs = new List<FormattedRun>();
        var bold = false; var italic = false; var underline = false;
        var buf = new System.Text.StringBuilder();
        void Flush()
        {
            if (buf.Length == 0) return;
            var t = buf.ToString(); buf.Clear();
            if (runs.Count > 0 && runs[^1].Bold == bold && runs[^1].Italic == italic && runs[^1].Underline == underline)
                runs[^1] = runs[^1] with { Text = runs[^1].Text + t };
            else runs.Add(new FormattedRun(t, bold, italic, underline));
        }
        for (var i = 0; i < text.Length; i++)
        {
            if (text[i] == '*' && i + 1 < text.Length && text[i + 1] == '*') { Flush(); bold = !bold; i++; }
            else if (text[i] == '+' && i + 1 < text.Length && text[i + 1] == '+') { Flush(); underline = !underline; i++; }
            else if (text[i] == '*') { Flush(); italic = !italic; }
            else buf.Append(text[i]);
        }
        Flush();
        return runs;
    }
}

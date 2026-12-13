using System.Globalization;
using System.Text;
using ListPad.Core.Models;
namespace ListPad.Core.Services;

public enum ListExportFormat { Markdown, Csv, Html }

/// <summary>
/// Selective export and import of a single list (v0.2.0). Export writes one
/// list to Markdown, CSV, or HTML. Import reads a Markdown or CSV file and
/// creates a new list; it never touches existing lists. The full ZIP
/// backup stays the all-data path.
/// </summary>
public sealed class ListTransferService
{
    private readonly IDataService _data;
    public ListTransferService(IDataService data) => _data = data;

    public static ListExportFormat FormatForPath(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".md" or ".markdown" => ListExportFormat.Markdown,
        ".csv" => ListExportFormat.Csv,
        ".html" or ".htm" => ListExportFormat.Html,
        _ => throw new ArgumentException("Export file must end in .md, .csv, or .html.", nameof(path)),
    };

    public string Render(PadList list, ListExportFormat format) => format switch
    {
        ListExportFormat.Markdown => RenderMarkdown(list),
        ListExportFormat.Csv => RenderCsv(list),
        _ => RenderHtml(list),
    };

    public async Task ExportListAsync(PadList list, string path)
    {
        var format = FormatForPath(path);
        var dir = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        await File.WriteAllTextAsync(path, Render(list, format), new UTF8Encoding(false));
    }

    public async Task<PadList> ImportListAsync(string path)
    {
        if (!File.Exists(path)) throw new FileNotFoundException("Import file not found.", path);
        var text = await File.ReadAllTextAsync(path);
        var list = Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".md" or ".markdown" => ParseMarkdown(text, Path.GetFileNameWithoutExtension(path)),
            ".csv" => ParseCsv(text, Path.GetFileNameWithoutExtension(path)),
            _ => throw new ArgumentException("Import file must be Markdown (.md) or CSV (.csv).", nameof(path)),
        };
        await _data.SaveListAsync(list);
        var saved = list.Items;
        list.Items = new List<ListItem>();
        foreach (var item in saved)
        {
            item.ListId = list.Id;
            await _data.SaveItemAsync(item);
            list.Items.Add(item);
        }
        return list;
    }

    // ---- Markdown ----
    public static string RenderMarkdown(PadList list)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"# {list.Title}");
        if (!string.IsNullOrWhiteSpace(list.Description)) sb.AppendLine().AppendLine(list.Description);
        if (list.Tags.Count > 0) sb.AppendLine().AppendLine($"Tags: {TagSet.Format(list.Tags)}");
        sb.AppendLine();
        foreach (var item in list.Items.OrderBy(i => i.SortOrder))
        {
            sb.Append(item.IsChecked ? "- [x] " : "- [ ] ").Append(item.Text);
            if (item.Priority != Priority.Normal) sb.Append($" (!{item.Priority.ToString().ToLowerInvariant()})");
            if (item.DueDate.HasValue) sb.Append($" (due {item.DueDate.Value:yyyy-MM-dd})");
            if (item.Tags.Count > 0) sb.Append($" #{string.Join(" #", TagSet.Normalize(item.Tags).Select(t => t.Replace(' ', '-')))}");
            sb.AppendLine();
        }
        return sb.ToString();
    }

    public static PadList ParseMarkdown(string text, string fallbackTitle)
    {
        var list = new PadList { Title = fallbackTitle };
        var order = 0;
        var titleSet = false;
        foreach (var raw in text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0) continue;
            if (!titleSet && line.StartsWith("# "))
            {
                list.Title = ListQuery.NormalizeTitle(line[2..].Trim());
                titleSet = true;
                continue;
            }
            if (line.StartsWith("Tags:", StringComparison.OrdinalIgnoreCase))
            {
                list.Tags = TagSet.Parse(line[5..]);
                continue;
            }
            var itemText = line;
            var isChecked = false;
            if (line.StartsWith("- [x] ", StringComparison.OrdinalIgnoreCase) || line.StartsWith("- [X] "))
            { isChecked = true; itemText = line[6..]; }
            else if (line.StartsWith("- [ ] ")) itemText = line[6..];
            else if (line.StartsWith("- ") || line.StartsWith("* ")) itemText = line[2..];
            else if (line.StartsWith("• ")) itemText = line[2..];
            var item = new ListItem { Text = itemText.Trim(), IsChecked = isChecked, SortOrder = order++ };
            // Trailing #tags are pulled back out of the item text first;
            // the export markers sit before them.
            var words = item.Text.Split(' ');
            var tags = new List<string>();
            while (words.Length > 0 && words[^1].StartsWith('#') && words[^1].Length > 1)
            {
                tags.Insert(0, words[^1][1..].Replace('-', ' '));
                words = words[..^1];
            }
            if (tags.Count > 0) { item.Text = string.Join(" ", words); item.Tags = tags; }
            // Trailing export markers: " (due yyyy-MM-dd)" and " (!priority)".
            var dueMatch = System.Text.RegularExpressions.Regex.Match(item.Text, @"\s\(due (\d{4}-\d{2}-\d{2})\)$");
            if (dueMatch.Success && DateTime.TryParse(dueMatch.Groups[1].Value, CultureInfo.InvariantCulture, DateTimeStyles.None, out var due))
            { item.DueDate = due; item.Text = item.Text[..^dueMatch.Length]; }
            var priMatch = System.Text.RegularExpressions.Regex.Match(item.Text, @"\s\(!(low|normal|high)\)$", System.Text.RegularExpressions.RegexOptions.IgnoreCase);
            if (priMatch.Success && Enum.TryParse<Priority>(priMatch.Groups[1].Value, true, out var pri))
            { item.Priority = pri; item.Text = item.Text[..^priMatch.Length]; }
            if (item.Text.Length > 0) list.Items.Add(item);
        }
        list.Title = ListQuery.NormalizeTitle(list.Title);
        return list;
    }

    // ---- CSV ----
    public static string RenderCsv(PadList list)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Text,Checked,DueDate,Priority,Tags");
        foreach (var item in list.Items.OrderBy(i => i.SortOrder))
        {
            sb.Append(CsvField(item.Text)).Append(',')
              .Append(item.IsChecked ? "true" : "false").Append(',')
              .Append(item.DueDate.HasValue ? item.DueDate.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : "").Append(',')
              .Append(item.Priority).Append(',')
              .Append(CsvField(TagSet.Format(item.Tags)))
              .AppendLine();
        }
        return sb.ToString();
    }

    public static PadList ParseCsv(string text, string title)
    {
        var list = new PadList { Title = ListQuery.NormalizeTitle(title) };
        var rows = ParseCsvRows(text);
        var order = 0;
        foreach (var row in rows.Skip(1)) // header row
        {
            if (row.Count == 0 || string.IsNullOrWhiteSpace(row[0])) continue;
            var item = new ListItem { Text = row[0].Trim(), SortOrder = order++ };
            if (row.Count > 1 && bool.TryParse(row[1], out var ch)) item.IsChecked = ch;
            if (row.Count > 2 && DateTime.TryParse(row[2], CultureInfo.InvariantCulture, DateTimeStyles.None, out var due)) item.DueDate = due;
            if (row.Count > 3 && Enum.TryParse<Priority>(row[3], true, out var pr)) item.Priority = pr;
            if (row.Count > 4) item.Tags = TagSet.Parse(row[4]);
            list.Items.Add(item);
        }
        return list;
    }

    private static string CsvField(string value) =>
        value.Contains(',') || value.Contains('"') || value.Contains('\n')
            ? "\"" + value.Replace("\"", "\"\"") + "\""
            : value;

    /// <summary>Minimal RFC-4180 row reader: quoted fields, escaped quotes,
    /// commas and newlines inside quotes.</summary>
    public static List<List<string>> ParseCsvRows(string text)
    {
        var rows = new List<List<string>>();
        var row = new List<string>();
        var field = new StringBuilder();
        var inQuotes = false;
        for (var i = 0; i < text.Length; i++)
        {
            var ch = text[i];
            if (inQuotes)
            {
                if (ch == '"' && i + 1 < text.Length && text[i + 1] == '"') { field.Append('"'); i++; }
                else if (ch == '"') inQuotes = false;
                else field.Append(ch);
            }
            else if (ch == '"') inQuotes = true;
            else if (ch == ',') { row.Add(field.ToString()); field.Clear(); }
            else if (ch == '\n' || ch == '\r')
            {
                if (ch == '\r' && i + 1 < text.Length && text[i + 1] == '\n') i++;
                row.Add(field.ToString()); field.Clear();
                rows.Add(row); row = new List<string>();
            }
            else field.Append(ch);
        }
        if (field.Length > 0 || row.Count > 0) { row.Add(field.ToString()); rows.Add(row); }
        return rows.Where(r => r.Count > 1 || (r.Count == 1 && r[0].Length > 0)).ToList();
    }

    // ---- HTML ----
    public static string RenderHtml(PadList list)
    {
        static string E(string s) => System.Net.WebUtility.HtmlEncode(s);
        var sb = new StringBuilder();
        sb.AppendLine("<!DOCTYPE html>");
        sb.AppendLine($"<html lang=\"en\"><head><meta charset=\"utf-8\"><title>{E(list.Title)}</title></head><body>");
        sb.AppendLine($"<h1>{E(list.Title)}</h1>");
        if (!string.IsNullOrWhiteSpace(list.Description)) sb.AppendLine($"<p>{E(list.Description)}</p>");
        if (list.Tags.Count > 0) sb.AppendLine($"<p>Tags: {E(TagSet.Format(list.Tags))}</p>");
        sb.AppendLine("<ul>");
        foreach (var item in list.Items.OrderBy(i => i.SortOrder))
        {
            sb.Append("<li>").Append(item.IsChecked ? "&#9746; " : "&#9744; ").Append(E(item.Text));
            if (item.DueDate.HasValue) sb.Append($" (due {item.DueDate.Value:yyyy-MM-dd})");
            if (item.Tags.Count > 0) sb.Append($" [{E(TagSet.Format(item.Tags))}]");
            sb.AppendLine("</li>");
        }
        sb.AppendLine("</ul></body></html>");
        return sb.ToString();
    }
}

using System.IO;
using ListPad.Core.Models;

namespace ListPad.Core.Services;

/// <summary>One parsed paste row: the text (interior spacing preserved)
/// and its check state from the Markdown checkbox prefix.</summary>
public sealed record PastedRow(string Text, bool IsChecked);

/// <summary>
/// Desk rules from the redesign prompt: safe paste parsing and civil
/// date semantics. Due dates are civil dates (what a DatePicker shows),
/// never UTC instants; edit timestamps are UTC instants and are compared
/// against a LOCAL date through the user's zone.
/// </summary>
public static class DeskRules
{
    public static IReadOnlyList<PastedRow> ParsePaste(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (text.Length > 262_144)
            throw new InvalidDataException("Paste is too large. Split it into smaller parts.");
        using var source = new StringReader(text);
        var rows = new List<PastedRow>();
        while (source.ReadLine() is { } raw)
        {
            var line = raw.Trim();
            if (line.Length == 0) continue;
            var isChecked = false;
            if (line.StartsWith("- [x] ", StringComparison.OrdinalIgnoreCase))
            {
                line = line[6..].Trim();
                isChecked = true;
            }
            else if (line.StartsWith("- [ ] ", StringComparison.Ordinal))
            {
                line = line[6..].Trim();
            }

            if (line.Length == 0) continue;
            if (line.Length > 4096 || rows.Count >= 1000)
                throw new InvalidDataException("Paste exceeds the checklist limits.");
            rows.Add(new(line, isChecked));
        }
        return rows.AsReadOnly();
    }

    public static DateOnly LocalToday(TimeProvider clock, TimeZoneInfo zone) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), zone).DateTime);

    public static bool EditedOn(DateTime modified, DateOnly localDate, TimeZoneInfo zone)
    {
        var utc = modified.Kind switch
        {
            DateTimeKind.Utc => modified,
            DateTimeKind.Local => modified.ToUniversalTime(),
            _ => DateTime.SpecifyKind(modified, DateTimeKind.Utc)
        };
        return DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(utc, zone)) == localDate;
    }

    /// <summary>Due semantics: an incomplete item whose civil due date is
    /// today or earlier. The stored DueDate keeps its date parts; no
    /// timezone conversion is ever applied to it.</summary>
    public static bool IsDue(ListItem item, DateOnly localDate) =>
        !item.IsChecked && item.DueDate is DateTime due &&
        DateOnly.FromDateTime(due) <= localDate;
}

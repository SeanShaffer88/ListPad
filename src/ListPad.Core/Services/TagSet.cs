namespace ListPad.Core.Services;

/// <summary>
/// Parses and formats free-form tag text. Tags are stored as typed
/// (case preserved), trimmed, and de-duplicated case-insensitively.
/// Matching is always case-insensitive.
/// </summary>
public static class TagSet
{
    public static List<string> Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var tags = new List<string>();
        foreach (var part in text.Split(new[] { ',', ';' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var tag = part.Trim().TrimStart('#').Trim();
            if (tag.Length == 0) continue;
            if (seen.Add(tag)) tags.Add(tag);
        }
        return tags;
    }

    public static List<string> Normalize(IEnumerable<string>? tags)
    {
        if (tags == null) return new List<string>();
        return Parse(string.Join(",", tags));
    }

    public static string Format(IEnumerable<string>? tags) =>
        tags == null ? string.Empty : string.Join(", ", Normalize(tags));

    public static bool Contains(IEnumerable<string>? tags, string tag) =>
        tags != null && tags.Any(t => string.Equals(t, tag, StringComparison.OrdinalIgnoreCase));
}

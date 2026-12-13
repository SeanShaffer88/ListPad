using ListPad.Core.Models;
namespace ListPad.Core.Services;
public static class ListQuery
{
    public static IEnumerable<PadList> Sort(IEnumerable<PadList> lists) =>
        lists.OrderByDescending(l => l.IsPinned).ThenByDescending(l => l.ModifiedAt);
    public static IEnumerable<PadList> ApplyFilter(IEnumerable<PadList> lists, SmartFilter filter, int? categoryId = null, DateTime? nowUtc = null, bool includeHidden = false)
    {
        var now = nowUtc ?? DateTime.UtcNow;
        // Hidden lists are excluded from every view and filter unless the
        // caller explicitly asks to show them.
        if (!includeHidden) lists = lists.Where(l => !l.IsHidden);
        IEnumerable<PadList> q = filter switch
        {
            SmartFilter.Pinned => lists.Where(l => l.IsPinned && !l.IsArchived),
            SmartFilter.Today => lists.Where(l => !l.IsArchived && l.ModifiedAt.Date == now.Date),
            SmartFilter.Archived => lists.Where(l => l.IsArchived),
            _ => lists.Where(l => !l.IsArchived),
        };
        if (categoryId.HasValue) q = q.Where(l => l.CategoryId == categoryId.Value);
        return Sort(q);
    }
    public static bool Matches(PadList list, string query)
    {
        if (string.IsNullOrWhiteSpace(query)) return true;
        query = query.Trim();
        return list.Title.Contains(query, StringComparison.OrdinalIgnoreCase)
            || (list.Description?.Contains(query, StringComparison.OrdinalIgnoreCase) ?? false)
            || TagSet.Contains(list.Tags, query)
            || list.Items.Any(i => i.Text.Contains(query, StringComparison.OrdinalIgnoreCase) || TagSet.Contains(i.Tags, query));
    }
    /// <summary>True when the list carries the tag itself, or any of its
    /// items carries it. Tag match is case-insensitive.</summary>
    public static bool MatchesTag(PadList list, string? tag)
    {
        if (string.IsNullOrWhiteSpace(tag)) return true;
        tag = tag.Trim();
        return TagSet.Contains(list.Tags, tag) || list.Items.Any(i => TagSet.Contains(i.Tags, tag));
    }
    /// <summary>All sidebar/search criteria for one pass over the lists.</summary>
    public sealed record FilterOptions(SmartFilter Filter = SmartFilter.All, int? CategoryId = null, string? Tag = null, bool IncludeArchived = false, bool IncludeHidden = false, string? Query = null, DateTime? NowUtc = null);
    /// <summary>
    /// The one combined filter (v0.2.0). Smart filter, category, tag, and
    /// text search all combine (AND). Archived handling: the Archived smart
    /// filter always shows archived lists only; any other smart filter
    /// shows active lists only, unless <see cref="FilterOptions.IncludeArchived"/>
    /// is set — search sets it, so search reaches archived lists too.
    /// </summary>
    public static IEnumerable<PadList> Filter(IEnumerable<PadList> lists, FilterOptions options)
    {
        var now = options.NowUtc ?? DateTime.UtcNow;
        if (!options.IncludeHidden) lists = lists.Where(l => !l.IsHidden);
        IEnumerable<PadList> q = options.Filter switch
        {
            SmartFilter.Pinned => lists.Where(l => l.IsPinned && !l.IsArchived),
            SmartFilter.Today => lists.Where(l => !l.IsArchived && l.ModifiedAt.Date == now.Date),
            SmartFilter.Archived => lists.Where(l => l.IsArchived),
            _ => options.IncludeArchived ? lists : lists.Where(l => !l.IsArchived),
        };
        if (options.CategoryId.HasValue) q = q.Where(l => l.CategoryId == options.CategoryId.Value);
        if (!string.IsNullOrWhiteSpace(options.Tag)) q = q.Where(l => MatchesTag(l, options.Tag));
        if (!string.IsNullOrWhiteSpace(options.Query)) q = q.Where(l => Matches(l, options.Query));
        return Sort(q);
    }
    public static IEnumerable<PadList> Search(IEnumerable<PadList> lists, string query, bool includeHidden = false)
    {
        if (!includeHidden) lists = lists.Where(l => !l.IsHidden);
        return Sort(lists.Where(l => Matches(l, query)));
    }
    public static List<ListItem> Reorder(List<ListItem> items, int fromIndex, int toIndex)
    {
        if (fromIndex < 0 || fromIndex >= items.Count || toIndex < 0 || toIndex >= items.Count) return items;
        var item = items[fromIndex]; items.RemoveAt(fromIndex); items.Insert(toIndex, item);
        for (int i = 0; i < items.Count; i++) items[i].SortOrder = i;
        return items;
    }
    public static List<ListItem> Move(List<ListItem> items, int itemId, int delta)
    {
        var idx = items.FindIndex(i => i.Id == itemId);
        if (idx < 0) return items;
        return Reorder(items.OrderBy(i=>i.SortOrder).ToList(), idx, Math.Clamp(idx+delta,0,items.Count-1));
    }
    public static string NormalizeTitle(string? title) => string.IsNullOrWhiteSpace(title) ? "Untitled List" : title.Trim();
}

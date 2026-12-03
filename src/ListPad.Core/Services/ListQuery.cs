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
            || list.Items.Any(i => i.Text.Contains(query, StringComparison.OrdinalIgnoreCase));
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

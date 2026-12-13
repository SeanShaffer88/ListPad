namespace ListPad.Core.Models;
public enum Priority { Low, Normal, High }
public enum SmartFilter { All, Pinned, Today, Archived }
public class PadList
{
    public int Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public int? CategoryId { get; set; }
    public bool IsPinned { get; set; }
    public bool IsArchived { get; set; }
    public bool IsHidden { get; set; }
    /// <summary>The one Inbox list (schema v4). Identity is this flag,
    /// never the title: a user list named "Inbox" is not the Inbox. A
    /// unique partial index guarantees at most one Inbox per database.</summary>
    public bool IsInbox { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime ModifiedAt { get; set; } = DateTime.UtcNow;
    /// <summary>Free-form tags on the list itself (schema v3). Stored in the
    /// ListTags table; carried in backup JSON so tags survive restore.</summary>
    public List<string> Tags { get; set; } = new();
    public List<ListItem> Items { get; set; } = new();
}
public class ListItem
{
    public int Id { get; set; }
    public int ListId { get; set; }
    public string Text { get; set; } = string.Empty;
    public bool IsChecked { get; set; }
    public int SortOrder { get; set; }
    public DateTime? DueDate { get; set; }
    public Priority Priority { get; set; } = Priority.Normal;
    /// <summary>Free-form tags on the item (schema v3, ItemTags table).</summary>
    public List<string> Tags { get; set; } = new();
    /// <summary>Optional link to another checklist (schema v5). The
    /// item stays a normal row in its own list; the link is an edge to
    /// the target list, never a copy and never a move. Deleting the
    /// target clears the link (ON DELETE SET NULL, applied in the
    /// delete transaction as well).</summary>
    public int? LinkedListId { get; set; }
}
/// <summary>A named saved view (schema v4). It stores filter state —
/// query, category, tag, smart filter, archived flag, or the Due view —
/// never copies of lists. Saved views live in the workspace database and
/// ride in backups, so they travel with the collection.</summary>
public class SavedView
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public bool IsPinned { get; set; }
    public string? Query { get; set; }
    public int? CategoryId { get; set; }
    public string? Tag { get; set; }
    /// <summary>A <see cref="SmartFilter"/> name ("All", "Pinned",
    /// "Today", "Archived").</summary>
    public string Filter { get; set; } = "All";
    public bool IncludeArchived { get; set; }
    public bool IsDueView { get; set; }
}
public class Category
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public string ColorHex { get; set; } = "#DC2645";
}
/// <summary>One item line stored inside a <see cref="ListTemplate"/>.</summary>
public class TemplateItem
{
    public string Text { get; set; } = string.Empty;
    public Priority Priority { get; set; } = Priority.Normal;
    public List<string> Tags { get; set; } = new();
}
/// <summary>A reusable list shape (v0.2.0). Templates persist in the
/// Templates table and ride in backup snapshots, so they survive
/// backup/restore. Creating a list from a template copies title,
/// description, tags, and item text; new items start unchecked.</summary>
public class ListTemplate
{
    public int Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public string Title { get; set; } = string.Empty;
    public string? Description { get; set; }
    public List<string> Tags { get; set; } = new();
    public List<TemplateItem> Items { get; set; } = new();
}

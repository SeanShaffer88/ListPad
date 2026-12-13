using ListPad.Core.Models;
namespace ListPad.Core.Services;

/// <summary>What a restore could not carry over exactly. Counts and
/// plain-language notes; shown to the user after a restore.</summary>
public sealed class RestoreReport
{
    public int UnresolvedLinks { get; set; }
    public List<string> Notes { get; } = new();
    public bool HasNotes => Notes.Count > 0;
}
public interface IDataService
{
    Task InitializeAsync();
    Task<IReadOnlyList<PadList>> GetListsAsync(bool includeArchived = false);
    Task<PadList?> GetListWithItemsAsync(int id);
    Task<PadList> SaveListAsync(PadList list);
    Task DeleteListAsync(int id);
    Task ArchiveListAsync(int id, bool archived = true);
    Task HideListAsync(int id, bool hidden = true);
    Task<IReadOnlyList<ListItem>> GetItemsAsync(int listId);
    Task<ListItem> SaveItemAsync(ListItem item);
    Task DeleteItemAsync(int id);
    Task ReorderItemsAsync(int listId, IReadOnlyList<int> orderedItemIds);
    Task<IReadOnlyList<Category>> GetCategoriesAsync();
    Task<Category> SaveCategoryAsync(Category category);
    Task DeleteCategoryAsync(int id);
    Task<IReadOnlyList<PadList>> SearchListsAsync(string query);
    Task<IReadOnlyList<ListTemplate>> GetTemplatesAsync();
    Task<ListTemplate> SaveTemplateAsync(ListTemplate template);
    Task DeleteTemplateAsync(int id);
    /// <summary>Replaces the whole collection with a validated backup
    /// snapshot in ONE transaction, preserving the snapshot's timestamps.
    /// A failure leaves the current collection untouched. The report
    /// names anything that could not be restored as-is (link edges
    /// whose target list is not in the snapshot).</summary>
    Task<RestoreReport> ReplaceAllAsync(BackupSnapshot snapshot, CancellationToken ct = default);
    /// <summary>The one Inbox list, created lazily on explicit capture.</summary>
    Task<PadList> GetOrCreateInboxAsync();
    /// <summary>Appends paste rows to a list atomically; returns the
    /// new item IDs (the paste's undo entry needs them).</summary>
    Task<IReadOnlyList<int>> AppendItemsAsync(int listId, IReadOnlyList<PastedRow> rows, CancellationToken ct = default);
    /// <summary>Creates a list with all its items in ONE transaction.</summary>
    Task<PadList> CreateListWithItemsAsync(PadList list, IReadOnlyList<ListItem> items, CancellationToken ct = default);
    /// <summary>Restores a backup as COPIES alongside the current data:
    /// new IDs everywhere, link edges remapped inside the copy set, an
    /// incoming Inbox merged into the live Inbox (never a second one),
    /// categories merged by name. One transaction.</summary>
    Task<RestoreReport> ImportSnapshotAsCopyAsync(BackupSnapshot snapshot, CancellationToken ct = default);
    Task<IReadOnlyList<SavedView>> GetSavedViewsAsync();
    /// <summary>Links an item to another checklist. Rejects self-links
    /// and cycles in the same transaction that writes the edge.</summary>
    Task LinkItemAsync(int itemId, int targetListId, CancellationToken ct = default);
    Task UnlinkItemAsync(int itemId, CancellationToken ct = default);
    /// <summary>Turns an item into a new checklist titled with the
    /// item's text and links the item to it. One transaction.</summary>
    Task<PadList> ConvertItemToChecklistAsync(int itemId, CancellationToken ct = default);
    /// <summary>Grouped progress for a linked checklist target:
    /// checked items of total items.</summary>
    Task<(int Done, int Total)> GetLinkedProgressAsync(int listId);
    Task<SavedView> SaveSavedViewAsync(SavedView view);
    Task DeleteSavedViewAsync(int id);
}

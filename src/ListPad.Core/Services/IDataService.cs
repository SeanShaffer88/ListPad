using ListPad.Core.Models;
namespace ListPad.Core.Services;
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
    /// A failure leaves the current collection untouched.</summary>
    Task ReplaceAllAsync(BackupSnapshot snapshot, CancellationToken ct = default);
}

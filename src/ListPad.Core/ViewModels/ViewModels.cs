
using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ListPad.Core.Models;
using ListPad.Core.Services;
namespace ListPad.Core.ViewModels;
public partial class CategoryViewModel : ObservableObject
{
    public Category Model { get; }
    public CategoryViewModel(Category m){ Model=m; }
    public int Id => Model.Id;
    [ObservableProperty] private string _name = "";
    [ObservableProperty] private string _colorHex = "#DC2645";
    [ObservableProperty] private bool _isSelected;
    public void Sync(){ Name=Model.Name; ColorHex=Model.ColorHex; }
}
public partial class ListItemViewModel : ObservableObject
{
    /// <summary>The linked checklist's ID, if this item links to one.</summary>
    public int? LinkedListId => Model.LinkedListId;
    public bool HasLink => Model.LinkedListId != null;
    /// <summary>Display state for the link chip, filled by
    /// MainViewModel.RefreshLinksAsync (title + grouped progress).</summary>
    [ObservableProperty] private string? _linkedListTitle;
    [ObservableProperty] private string? _linkedProgressText;
    public void NotifyLinkChanged(){ OnPropertyChanged(nameof(LinkedListId)); OnPropertyChanged(nameof(HasLink)); }
    public ListItem Model { get; }
    /// <summary>Raised after the item's tags change, so the owning list can
    /// persist them. Set by <see cref="ListViewModel"/>.</summary>
    public Action<ListItemViewModel>? TagsChanged { get; set; }
    /// <summary>Raised after check state, due date, or priority changes,
    /// so the owning list can persist the edit at once. Text is NOT in
    /// this set: text saves on commit (focus leave / Enter), grouped as
    /// one edit. Set by <see cref="ListViewModel"/>.</summary>
    public Action<ListItemViewModel>? ItemEdited { get; set; }
    public ListItemViewModel(ListItem m){ Model=m; _text=m.Text; _isChecked=m.IsChecked; _dueDate=m.DueDate; _priority=m.Priority; _tagsText=TagSet.Format(m.Tags); }
    public int Id => Model.Id;
    [ObservableProperty] private string _text;
    [ObservableProperty] private bool _isChecked;
    [ObservableProperty] private DateTime? _dueDate;
    [ObservableProperty] private Priority _priority;
    /// <summary>Comma-separated tags for this item. Editing the text parses
    /// straight back into the model.</summary>
    [ObservableProperty] private string _tagsText;
    partial void OnTextChanged(string value){ Model.Text=value; }
    partial void OnIsCheckedChanged(bool value){ Model.IsChecked=value; ItemEdited?.Invoke(this); }
    partial void OnDueDateChanged(DateTime? value){ Model.DueDate=value; ItemEdited?.Invoke(this); }
    partial void OnPriorityChanged(Priority value){ Model.Priority=value; ItemEdited?.Invoke(this); }
    partial void OnTagsTextChanged(string value){ Model.Tags=TagSet.Parse(value); TagsChanged?.Invoke(this); }
}
public partial class ListViewModel : ObservableObject
{
    private readonly IDataService? _data;
    public PadList Model { get; }
    public ListViewModel(PadList m, IDataService? data=null){ Model=m; _data=data; _title=m.Title; _isPinned=m.IsPinned; _isArchived=m.IsArchived; _isHidden=m.IsHidden; _tagsText=TagSet.Format(m.Tags); Items.CollectionChanged += (_, _) => { OnPropertyChanged(nameof(ItemCount)); OnPropertyChanged(nameof(HasNoItems)); OnPropertyChanged(nameof(PreviewText)); }; foreach(var i in m.Items.OrderBy(x=>x.SortOrder)) Items.Add(Wrap(i)); }
    /// <summary>True when the checklist has no rows yet (the editor's
    /// inline empty state binds to this).</summary>
    public bool HasNoItems => Items.Count == 0;
    /// <summary>Status sink for save failures, set by the main view
    /// model. A failed save is shown in the UI, never only logged.</summary>
    public Action<string>? Notify { get; set; }
    private ListItemViewModel Wrap(ListItem i){ var vm=new ListItemViewModel(i); vm.TagsChanged=OnItemTagsChanged; vm.ItemEdited=OnItemEdited; return vm; }
    private async void OnItemTagsChanged(ListItemViewModel item){ if(_data!=null && item.Id!=0) await _data.SaveItemAsync(item.Model); }
    private bool _restoringItem;
    private async void OnItemEdited(ListItemViewModel item)
    {
        if(_data==null || item.Id==0 || _restoringItem) return;
        try { await _data.SaveItemAsync(item.Model); }
        catch(Exception ex)
        {
            // The view must not show a success that never committed:
            // restore the row from the database and say what happened.
            try
            {
                var fresh=(await _data.GetItemsAsync(Model.Id)).FirstOrDefault(x=>x.Id==item.Id);
                if(fresh!=null){ _restoringItem=true; item.Model.IsChecked=fresh.IsChecked; item.Model.DueDate=fresh.DueDate; item.Model.Priority=fresh.Priority; item.IsChecked=fresh.IsChecked; item.DueDate=fresh.DueDate; item.Priority=fresh.Priority; _restoringItem=false; }
            }
            catch { }
            Notify?.Invoke("Could not save that change: " + ex.Message);
        }
    }
    /// <summary>Commits an item's text edit (focus leave / Enter in the
    /// shell). One call is one edit, however many keystrokes it held.</summary>
    public async Task CommitItemTextAsync(ListItemViewModel? item)
    {
        if(_data==null || item==null || item.Id==0) return;
        try { await _data.SaveItemAsync(item.Model); }
        catch(Exception ex) { Notify?.Invoke("Could not save that edit: " + ex.Message); }
    }
    public int Id => Model.Id;
    [ObservableProperty] private string _title;
    [ObservableProperty] private bool _isPinned;
    [ObservableProperty] private bool _isArchived;
    [ObservableProperty] private bool _isHidden;
    // Card expansion is view state only (Leafpad's per-note expand/collapse);
    // it is not persisted on the model.
    [ObservableProperty] private bool _isExpanded = true;
    /// <summary>Comma-separated tags for this list. Editing parses back
    /// into the model and saves.</summary>
    [ObservableProperty] private string _tagsText = "";
    partial void OnTagsTextChanged(string value){ Model.Tags=TagSet.Parse(value); if(_data!=null && Model.Id!=0) _=_data.SaveListAsync(Model); }
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(AddItemCommand))]
    private string _newItemText = "";
    // Add stays disabled until the item box holds real text; the method
    // guard below remains as a second line of defence.
    public bool CanAddItem => !string.IsNullOrWhiteSpace(NewItemText);
    public ObservableCollection<ListItemViewModel> Items { get; } = new();
    public int ItemCount => Items.Count;
    public int CheckedCount => Items.Count(i=>i.IsChecked);
    public DateTime ModifiedAt => Model.ModifiedAt;
    public string? CategoryColor { get; set; }
    public string? CategoryName { get; set; }
    // Presentation-only helpers for the Leafpad-style card: the first few
    // item texts as bullet lines, shown under the card's metadata row.
    public string PreviewText => string.Join("\n", Items.Take(3).Select(i => "• " + i.Text));
    partial void OnTitleChanged(string value){ Model.Title=ListQuery.NormalizeTitle(value); }
    partial void OnIsPinnedChanged(bool value){ Model.IsPinned=value; }
    partial void OnIsHiddenChanged(bool value){ Model.IsHidden=value; }
    [RelayCommand] public async Task TogglePinAsync(){ IsPinned=!IsPinned; if(_data!=null) await _data.SaveListAsync(Model); }
    [RelayCommand] public async Task ToggleHideAsync(){ IsHidden=!IsHidden; if(_data!=null) await _data.SaveListAsync(Model); }
    [RelayCommand] public void ToggleExpand(){ IsExpanded=!IsExpanded; }
    [RelayCommand(CanExecute = nameof(CanAddItem))] public async Task AddItemAsync(){ if(string.IsNullOrWhiteSpace(NewItemText)) return; var item=new ListItem{ListId=Model.Id,Text=NewItemText.Trim(),SortOrder=Items.Count}; if(_data!=null && Model.Id!=0) await _data.SaveItemAsync(item); Items.Add(Wrap(item)); NewItemText=""; OnPropertyChanged(nameof(ItemCount)); }
    /// <summary>Moves one item by a relative step (keyboard Ctrl+Up /
    /// Ctrl+Down path). Out-of-range moves do nothing.</summary>
    public async Task MoveItemAsync(ListItemViewModel? item, int delta){ if(item==null) return; if(delta<0) await MoveItemUpAsync(item); else if(delta>0) await MoveItemDownAsync(item); }
    /// <summary>Raised after an item delete commits, with a snapshot
    /// of the deleted row. The main view model turns it into an undo
    /// entry. Set by MainViewModel.WrapVm.</summary>
    public Action<ListItem>? ItemDeletedHook { get; set; }
    [RelayCommand] public async Task DeleteItemAsync(ListItemViewModel? item){ if(item==null) return; var snapshot=new ListItem{ ListId=item.Model.ListId, Text=item.Model.Text, IsChecked=item.Model.IsChecked, SortOrder=item.Model.SortOrder, DueDate=item.Model.DueDate, Priority=item.Model.Priority, Tags=new List<string>(item.Model.Tags), LinkedListId=item.Model.LinkedListId }; Items.Remove(item); if(_data!=null && item.Id!=0){ await _data.DeleteItemAsync(item.Id); ItemDeletedHook?.Invoke(snapshot); } OnPropertyChanged(nameof(ItemCount)); }
    [RelayCommand] public async Task MoveItemUpAsync(ListItemViewModel? item){ if(item==null) return; var idx=Items.IndexOf(item); if(idx<=0) return; Items.Move(idx,idx-1); await PersistOrderAsync(); }
    [RelayCommand] public async Task MoveItemDownAsync(ListItemViewModel? item){ if(item==null) return; var idx=Items.IndexOf(item); if(idx<0||idx>=Items.Count-1) return; Items.Move(idx,idx+1); await PersistOrderAsync(); }
    public async Task PersistOrderAsync(){ for(int i=0;i<Items.Count;i++) Items[i].Model.SortOrder=i; if(_data!=null && Model.Id!=0) await _data.ReorderItemsAsync(Model.Id, Items.Select(x=>x.Id).ToList()); }
}
/// <summary>One search result row. A title hit is a list row; an item
/// hit is an item row that opens the exact item, not just its list.</summary>
public sealed class SearchRowViewModel
{
    public required int ListId { get; init; }
    public int? ItemId { get; init; }
    public required string ListTitle { get; init; }
    public required string Snippet { get; init; }
    public bool IsItemRow => ItemId != null;
}

/// <summary>One bounded undo entry: a plain description plus the
/// inverse operation. The inverse checks the expected post-state
/// before it writes (compare-and-swap) and returns false when the
/// world has changed, so Undo never guesses.</summary>
public sealed class UndoEntry
{
    public required string Description { get; init; }
    public required Func<Task<bool>> TryUndoAsync { get; init; }
}

public partial class MainViewModel : ObservableObject
{
    private readonly IDataService _data;
    private readonly TimeProvider _clock;
    private readonly TimeZoneInfo _zone;
    public MainViewModel(IDataService data, TimeProvider? clock = null, TimeZoneInfo? zone = null){ _data=data; _clock=clock ?? TimeProvider.System; _zone=zone ?? TimeZoneInfo.Local; FilteredLists.CollectionChanged += (_, _) => { OnPropertyChanged(nameof(HasLists)); OnPropertyChanged(nameof(IsFilteredEmpty)); }; Lists.CollectionChanged += (_, _) => OnPropertyChanged(nameof(IsCollectionEmpty)); }
    public ObservableCollection<SearchRowViewModel> SearchRows { get; } = new();
    public ObservableCollection<DueRow> DueRows { get; } = new();
    public ObservableCollection<SavedView> SavedViews { get; } = new();
    /// <summary>True while the Due view owns the shelf.</summary>
    [ObservableProperty] private bool _isDueView;
    /// <summary>User-facing status line (save failures, view problems,
    /// paste results). Errors live here in the UI, never only in a log.</summary>
    [ObservableProperty] private string? _statusMessage;
    /// <summary>Raised when a search row or due row asks the shell to
    /// scroll to and focus one item (null item = the list itself).</summary>
    public event Action<ListViewModel, int?>? ItemFocusRequested;
    /// <summary>Desk layout state (rail/shelf/editor, compact mode).</summary>
    public DeskLayoutState Layout { get; } = new();
    /// <summary>No lists exist at all. The empty-collection state offers
    /// New list, Paste, and an optional sample.</summary>
    public bool IsCollectionEmpty => Lists.Count == 0;
    /// <summary>Lists exist but the current filters hide every one. The
    /// filtered-to-zero state offers Clear filters.</summary>
    public bool IsFilteredEmpty => Lists.Count > 0 && FilteredLists.Count == 0;
    public ObservableCollection<ListViewModel> Lists { get; } = new();
    public ObservableCollection<ListViewModel> FilteredLists { get; } = new();
    public ObservableCollection<CategoryViewModel> Categories { get; } = new();
    /// <summary>Every tag in use, on any list or item. Drives the sidebar
    /// tag list. Rebuilt on load and after tag edits.</summary>
    public ObservableCollection<string> AllTags { get; } = new();
    public ObservableCollection<ListTemplate> Templates { get; } = new();
    /// <summary>Raised by <see cref="NewCategoryCommand"/>; the shell shows
    /// the category dialog and then calls <see cref="AddCategoryAsync"/>.</summary>
    public event Action? CategoryCreationRequested;
    // Empty-state state for the views: the detail pane and the
    // expand/collapse-all buttons bind to these, so nothing that acts on a
    // list renders live when no list exists or none is selected.
    public bool HasSelectedList => SelectedList != null;
    public bool HasLists => FilteredLists.Count > 0;
    public bool CanDeleteSelected => SelectedList != null;
    public string ShowHiddenToolTip => ShowHidden ? "Hide hidden lists" : "Show hidden lists";
    public string GridViewToolTip => IsGridView ? "Grid view is on" : "Grid view is off";
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedList))]
    [NotifyCanExecuteChangedFor(nameof(DeleteSelectedCommand))]
    private ListViewModel? _selectedList;
    [ObservableProperty] private string _searchText = "";
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(GridViewToolTip))]
    private bool _isGridView;
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowHiddenToolTip))]
    private bool _showHidden;
    [ObservableProperty] private bool _isReadMode;
    [ObservableProperty] private SmartFilter _currentFilter = SmartFilter.All;
    [ObservableProperty] private CategoryViewModel? _selectedCategory;
    /// <summary>The sidebar tag filter. Null or empty means no tag filter.</summary>
    [ObservableProperty] private string? _selectedTag;
    /// <summary>When true, normal views include archived lists. Text search
    /// always searches archived lists too (see ApplyFilter).</summary>
    [ObservableProperty] private bool _includeArchived;
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(CreateFromSelectedTemplateCommand))]
    [NotifyCanExecuteChangedFor(nameof(DeleteSelectedTemplateCommand))]
    private ListTemplate? _selectedTemplate;
    public bool IsSearching => !string.IsNullOrWhiteSpace(SearchText);
    partial void OnSearchTextChanged(string value){ OnPropertyChanged(nameof(IsSearching)); ApplyFilter(); }
    partial void OnCurrentFilterChanged(SmartFilter value){ IsDueView=false; ApplyFilter(); }
    partial void OnSelectedCategoryChanged(CategoryViewModel? value)=>ApplyFilter();
    partial void OnSelectedTagChanged(string? value)=>ApplyFilter();
    partial void OnIncludeArchivedChanged(bool value)=>ApplyFilter();
    partial void OnShowHiddenChanged(bool value)=>ApplyFilter();
    public async Task LoadAsync(){ Lists.Clear(); Categories.Clear(); Templates.Clear(); foreach(var c in await _data.GetCategoriesAsync()){ var vm=new CategoryViewModel(c); vm.Sync(); Categories.Add(vm);} foreach(var l in await _data.GetListsAsync(true)) Lists.Add(WrapVm(l)); foreach(var t in await _data.GetTemplatesAsync()) Templates.Add(t); SavedViews.Clear(); foreach(var v in await _data.GetSavedViewsAsync()) SavedViews.Add(v); RefreshTags(); ApplyFilter(); await RefreshLinksAsync(); }
    /// <summary>Creates a list view model wired for category display and
    /// for save-failure reporting into the status line.</summary>
    public ListViewModel WrapVm(PadList model){ var vm=new ListViewModel(model,_data); var cat=Categories.FirstOrDefault(c=>c.Id==model.CategoryId); vm.CategoryColor=cat?.ColorHex; vm.CategoryName=cat?.Name; vm.Notify=msg=>StatusMessage=msg; vm.ItemDeletedHook=snap=>PushItemUndo(vm, snap); return vm; }
    public void RefreshTags()
    {
        var tags = Lists.SelectMany(l => l.Model.Tags.Concat(l.Model.Items.SelectMany(i => i.Tags)))
            .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(t => t, StringComparer.OrdinalIgnoreCase).ToList();
        AllTags.Clear(); foreach(var t in tags) AllTags.Add(t);
        if (SelectedTag != null && !AllTags.Contains(SelectedTag, StringComparer.OrdinalIgnoreCase)) SelectedTag = null;
    }
    public void ApplyFilter()
    {
        FilteredLists.Clear();
        // One combined pass: smart filter + category + tag + text. Search
        // reaches archived lists; browsing does, only when IncludeArchived
        // is on. The Archived smart filter always shows archived only.
        var searching = !string.IsNullOrWhiteSpace(SearchText);
        var filtered = ListQuery.Filter(Lists.Select(x=>x.Model), new ListQuery.FilterOptions(
            Filter: CurrentFilter,
            CategoryId: SelectedCategory?.Id,
            Tag: SelectedTag,
            IncludeArchived: IncludeArchived || searching,
            IncludeHidden: ShowHidden,
            Query: searching ? SearchText : null,
            LocalToday: DeskRules.LocalToday(_clock, _zone),
            Zone: _zone)).ToList();
        var ids = filtered.Select(x=>x.Id).ToHashSet();
        foreach(var vm in ListQuery.Sort(Lists.Where(x=>ids.Contains(x.Id)).Select(x=>x.Model)).Select(m=>Lists.First(x=>x.Model==m))) FilteredLists.Add(vm);
        BuildSearchRows();
        RefreshDueRows();
    }
    private int _searchVersion;
    /// <summary>Search returns rows, not just filtered cards: one row
    /// per matching list title and one per matching item, so Enter can
    /// open the exact item. A version counter drops stale passes.</summary>
    private void BuildSearchRows()
    {
        var version = ++_searchVersion;
        SearchRows.Clear();
        if (string.IsNullOrWhiteSpace(SearchText)) return;
        var q = SearchText.Trim();
        foreach (var vm in Lists)
        {
            var list = vm.Model;
            if (list.IsHidden && !ShowHidden) continue;
            if (list.Title.Contains(q, StringComparison.OrdinalIgnoreCase))
                SearchRows.Add(new SearchRowViewModel { ListId = list.Id, ListTitle = list.Title, Snippet = "List" });
            foreach (var item in list.Items)
                if (item.Text.Contains(q, StringComparison.OrdinalIgnoreCase))
                    SearchRows.Add(new SearchRowViewModel { ListId = list.Id, ItemId = item.Id, ListTitle = list.Title, Snippet = item.Text });
        }
        if (version != _searchVersion) SearchRows.Clear();
    }
    /// <summary>Opens a search or due row: selects the list and asks
    /// the shell to focus the exact item. A deleted item falls back to
    /// the list with a status note — never a silent no-op.</summary>
    public void OpenRow(int listId, int? itemId)
    {
        var vm = Lists.FirstOrDefault(l => l.Id == listId);
        if (vm == null) { StatusMessage = "That list is gone."; return; }
        if (itemId is int id && vm.Items.All(i => i.Id != id)) { StatusMessage = "That item was deleted. The list is open instead."; itemId = null; }
        IsDueView = false;
        SelectedList = vm;
        ItemFocusRequested?.Invoke(vm, itemId);
    }
    public void RefreshDueRows(){ DueRows.Clear(); foreach (var row in DueQuery.Build(Lists.Select(x=>x.Model), DeskRules.LocalToday(_clock, _zone), ShowHidden)) DueRows.Add(row); }
    /// <summary>Recomputes the time-based views (Edited today, Due).
    /// The shell calls this at local midnight and on resume.</summary>
    public void RefreshTimeViews() => ApplyFilter();
    /// <summary>Shows the Due view in the shelf.</summary>
    [RelayCommand] public void ShowDue(){ IsDueView = true; }
    // ---- Saved views ----
    public async Task<SavedView> SaveCurrentViewAsync(string name)
    {
        var view = new SavedView { Name = name, Query = string.IsNullOrWhiteSpace(SearchText) ? null : SearchText.Trim(), CategoryId = SelectedCategory?.Id, Tag = SelectedTag, Filter = CurrentFilter.ToString(), IncludeArchived = IncludeArchived, IsDueView = IsDueView };
        await _data.SaveSavedViewAsync(view);
        SavedViews.Add(view);
        return view;
    }
    /// <summary>Applies a saved view. A view whose category is gone is
    /// NOT widened silently: nothing changes and the user is told.</summary>
    public void ApplySavedView(SavedView view)
    {
        if (view.CategoryId is int catId && Categories.All(c => c.Model.Id != catId)) { StatusMessage = $"The category in view '{view.Name}' no longer exists. The view was not applied."; return; }
        SearchText = view.Query ?? string.Empty;
        SelectedCategory = view.CategoryId is int id ? Categories.FirstOrDefault(c => c.Model.Id == id) : null;
        SelectedTag = view.Tag;
        IncludeArchived = view.IncludeArchived;
        CurrentFilter = !view.IsDueView && Enum.TryParse<SmartFilter>(view.Filter, out var f) ? f : SmartFilter.All;
        IsDueView = view.IsDueView;
        ApplyFilter();
    }
    public async Task TogglePinSavedViewAsync(SavedView view){ view.IsPinned = !view.IsPinned; await _data.SaveSavedViewAsync(view); var ordered = SavedViews.OrderByDescending(v => v.IsPinned).ThenBy(v => v.Name).ToList(); SavedViews.Clear(); foreach (var v in ordered) SavedViews.Add(v); }
    public async Task RenameSavedViewAsync(SavedView view, string name){ view.Name = name; await _data.SaveSavedViewAsync(view); }
    public async Task DeleteSavedViewAsync(SavedView view){ await _data.DeleteSavedViewAsync(view.Id); SavedViews.Remove(view); }
    // ---- Linked checklists ----
    /// <summary>Fills every link chip: the target's title and its
    /// grouped progress ("N of M done"), one query per target.</summary>
    public async Task RefreshLinksAsync()
    {
        var progress = new Dictionary<int, (int Done, int Total)>();
        foreach (var targetId in Lists.SelectMany(l => l.Items).Select(i => i.LinkedListId).OfType<int>().Distinct())
            progress[targetId] = await _data.GetLinkedProgressAsync(targetId);
        foreach (var list in Lists)
            foreach (var item in list.Items)
            {
                if (item.LinkedListId is int targetId)
                {
                    item.LinkedListTitle = Lists.FirstOrDefault(l => l.Id == targetId)?.Title ?? "Checklist";
                    if (progress.TryGetValue(targetId, out var p)) item.LinkedProgressText = $"{p.Done} of {p.Total} done";
                }
                else { item.LinkedListTitle = null; item.LinkedProgressText = null; }
            }
    }
    public async Task TurnIntoChecklistAsync(ListItemViewModel? item)
    {
        if (item == null || item.Id == 0) return;
        try
        {
            var created = await _data.ConvertItemToChecklistAsync(item.Id);
            item.Model.LinkedListId = created.Id;
            item.NotifyLinkChanged();
            var vm = WrapVm(await _data.GetListWithItemsAsync(created.Id) ?? created);
            Lists.Add(vm);
            ApplyFilter();
            await RefreshLinksAsync();
            StatusMessage = $"Created the checklist '{created.Title}' and linked the item to it.";
        }
        catch (Exception ex) { StatusMessage = ex.Message; }
    }
    public async Task LinkItemToAsync(ListItemViewModel? item, ListViewModel? target)
    {
        if (item == null || target == null || item.Id == 0) return;
        try
        {
            await _data.LinkItemAsync(item.Id, target.Id);
            item.Model.LinkedListId = target.Id;
            item.NotifyLinkChanged();
            await RefreshLinksAsync();
        }
        catch (Exception ex) { StatusMessage = ex.Message; }
    }
    public async Task UnlinkItemAsync(ListItemViewModel? item)
    {
        if (item == null || item.Id == 0) return;
        try
        {
            await _data.UnlinkItemAsync(item.Id);
            item.Model.LinkedListId = null;
            item.NotifyLinkChanged();
            await RefreshLinksAsync();
        }
        catch (Exception ex) { StatusMessage = ex.Message; }
    }
    /// <summary>Opens a linked checklist. Hidden targets stay hidden:
    /// the user is told to turn on Show hidden rather than the link
    /// silently revealing the list. Archived targets open read-only
    /// (the editor shows its archived banner).</summary>
    public void OpenLinked(ListItemViewModel? item)
    {
        if (item?.LinkedListId is not int targetId) return;
        var target = Lists.FirstOrDefault(l => l.Id == targetId);
        if (target == null) { StatusMessage = "That checklist no longer exists."; return; }
        if (target.IsHidden && !ShowHidden) { StatusMessage = "That checklist is hidden. Turn on Show hidden to open it."; return; }
        IsDueView = false;
        SelectedList = target;
        ItemFocusRequested?.Invoke(target, null);
    }

    // ---- Paste ----
    /// <summary>Pastes a checklist from text the user supplied. With no
    /// target, rows go to the Inbox (created lazily, here, on this
    /// explicit capture only). The append is one transaction; a parse
    /// or write failure adds nothing and says so.</summary>
    public async Task<int> PasteChecklistAsync(string text, int? targetListId = null)
    {
        IReadOnlyList<PastedRow> rows;
        try { rows = DeskRules.ParsePaste(text); }
        catch (InvalidDataException ex) { StatusMessage = ex.Message; return 0; }
        if (rows.Count == 0) { StatusMessage = "Nothing to paste: the text has no checklist lines."; return 0; }
        var targetId = targetListId ?? (await _data.GetOrCreateInboxAsync()).Id;
        IReadOnlyList<int> insertedIds;
        try { insertedIds = await _data.AppendItemsAsync(targetId, rows); }
        catch (Exception ex) { StatusMessage = "Paste failed, nothing was added: " + ex.Message; return 0; }
        var pastedTarget = targetId; var pastedIds = insertedIds;
        PushUndo(new UndoEntry{ Description="Paste items", TryUndoAsync=async () =>
        {
            var current = await _data.GetItemsAsync(pastedTarget);
            if (!pastedIds.All(id => current.Any(i => i.Id == id))) return false;
            foreach (var id in pastedIds) await _data.DeleteItemAsync(id);
            return true;
        }});
        await LoadAsync();
        var target = Lists.FirstOrDefault(l => l.Id == targetId);
        if (target != null) SelectedList = target;
        StatusMessage = $"Added {rows.Count} item{(rows.Count == 1 ? "" : "s")} to {target?.Title ?? "the list"}. Undo is available (Ctrl+Z).";
        return rows.Count;
    }
    [RelayCommand] public async Task NewListAsync(){ var list=new PadList{Title="Untitled List",CategoryId=SelectedCategory?.Id}; await _data.SaveListAsync(list); var vm=WrapVm(list); Lists.Insert(0,vm); ApplyFilter(); SelectedList=vm; }
    [RelayCommand(CanExecute = nameof(CanDeleteSelected))] public async Task DeleteSelectedAsync(){ if(SelectedList==null) return; var doomed=SelectedList; var snapshot=await _data.GetListWithItemsAsync(doomed.Id) ?? doomed.Model; await _data.DeleteListAsync(doomed.Id); Lists.Remove(doomed); SelectedList=null; RefreshTags(); ApplyFilter();
        PushUndo(new UndoEntry{ Description=$"Delete list '{snapshot.Title}'", TryUndoAsync=async () =>
        {
            // Compare-and-swap on the expected post-state: the delete
            // left no list with this ID. If one exists now, the world
            // changed — refuse rather than guess.
            if (await _data.GetListWithItemsAsync(snapshot.Id) != null) return false;
            var items=new List<ListItem>();
            foreach (var i in snapshot.Items.OrderBy(x=>x.SortOrder))
            {
                int? link=null;
                if (i.LinkedListId is int t && await _data.GetListWithItemsAsync(t) != null) link=t;
                items.Add(new ListItem{ Text=i.Text, IsChecked=i.IsChecked, SortOrder=i.SortOrder, DueDate=i.DueDate, Priority=i.Priority, Tags=new List<string>(i.Tags), LinkedListId=link });
            }
            var copy=new PadList{ Title=snapshot.Title, Description=snapshot.Description, CategoryId=snapshot.CategoryId, IsPinned=snapshot.IsPinned, IsHidden=snapshot.IsHidden, IsInbox=false, Tags=new List<string>(snapshot.Tags) };
            await _data.CreateListWithItemsAsync(copy, items);
            return true;
        }});
        StatusMessage=$"Deleted '{snapshot.Title}'. Undo is available (Ctrl+Z)."; }
    [RelayCommand] public async Task ArchiveSelectedAsync(){ if(SelectedList==null) return; await _data.ArchiveListAsync(SelectedList.Id,true); SelectedList.IsArchived=true; ApplyFilter(); }
    [RelayCommand] public async Task UnarchiveSelectedAsync(){ if(SelectedList==null) return; await _data.ArchiveListAsync(SelectedList.Id,false); SelectedList.IsArchived=false; ApplyFilter(); }
    [RelayCommand] public async Task HideSelectedAsync(){ if(SelectedList==null) return; var target=!SelectedList.IsHidden; await _data.HideListAsync(SelectedList.Id,target); SelectedList.IsHidden=target; ApplyFilter(); }
    [RelayCommand] public void ExpandAll(){ foreach(var l in FilteredLists) l.IsExpanded=true; }
    [RelayCommand] public void CollapseAll(){ foreach(var l in FilteredLists) l.IsExpanded=false; }
    [RelayCommand] public void ToggleViewMode(){ IsGridView=!IsGridView; }
    /// <summary>Clears every filter back to the plain All view. It must
    /// NOT turn on Show hidden: clearing filters is not a reveal.</summary>
    [RelayCommand] public void ClearFilters(){ SearchText=""; SelectedCategory=null; SelectedTag=null; IncludeArchived=false; CurrentFilter=SmartFilter.All; ApplyFilter(); }
    /// <summary>The optional sample list for the empty-collection state.
    /// It is only ever created by this explicit command, never
    /// automatically, and it is a normal list the user can delete.</summary>
    [RelayCommand] public async Task CreateSampleListAsync()
    {
        var list = new PadList { Title = "Sample: Weekend trip" };
        await _data.SaveListAsync(list);
        var order = 0;
        foreach (var (text, done) in new[] { ("passport", true), ("charge phone", false), ("book the train", false) })
            await _data.SaveItemAsync(new ListItem { ListId = list.Id, Text = text, IsChecked = done, SortOrder = order++ });
        var vm = WrapVm(await _data.GetListWithItemsAsync(list.Id) ?? list);
        Lists.Insert(0, vm); RefreshTags(); ApplyFilter(); SelectedList = vm;
    }
    [RelayCommand] public void SetFilter(string? name){ if(Enum.TryParse<SmartFilter>(name,true,out var f)) CurrentFilter=f; }
    /// <summary>Ctrl+Shift+N: asks the shell to show the category dialog.</summary>
    [RelayCommand] public void NewCategory(){ CategoryCreationRequested?.Invoke(); }
    public async Task AddCategoryAsync(Category category){ await _data.SaveCategoryAsync(category); var vm=new CategoryViewModel(category); vm.Sync(); Categories.Add(vm); }
    /// <summary>Moves the selected list's item by one step (Ctrl+Up /
    /// Ctrl+Down). The shell passes the item focused in the detail pane.</summary>
    public async Task MoveSelectedItemAsync(ListItemViewModel? item, int delta){ if(SelectedList!=null) await SelectedList.MoveItemAsync(item, delta); }
    // ---- Undo (bounded, compare-and-swap) ----
    private readonly List<UndoEntry> _undoStack = new();
    private const int UndoCapacity = 10;
    public bool CanUndo => _undoStack.Count > 0;
    private void PushUndo(UndoEntry entry){ _undoStack.Add(entry); if(_undoStack.Count>UndoCapacity) _undoStack.RemoveAt(0); OnPropertyChanged(nameof(CanUndo)); }
    private void PushItemUndo(ListViewModel owner, ListItem snapshot)
    {
        PushUndo(new UndoEntry{ Description=$"Delete item '{snapshot.Text}'", TryUndoAsync=async () =>
        {
            var list = await _data.GetListWithItemsAsync(snapshot.ListId);
            if (list == null) return false;
            if (list.Items.Any(i => i.Id == snapshot.Id)) return false;
            int? link = null;
            if (snapshot.LinkedListId is int t && await _data.GetListWithItemsAsync(t) != null) link = t;
            await _data.SaveItemAsync(new ListItem{ ListId=snapshot.ListId, Text=snapshot.Text, IsChecked=snapshot.IsChecked, SortOrder=snapshot.SortOrder, DueDate=snapshot.DueDate, Priority=snapshot.Priority, Tags=new List<string>(snapshot.Tags), LinkedListId=link });
            return true;
        }});
        StatusMessage=$"Deleted '{snapshot.Text}'. Undo is available (Ctrl+Z).";
    }
    /// <summary>Undoes the most recent destructive action when the
    /// world still matches the expected post-state. Ctrl+Z in text
    /// fields stays with the text editor — the shell only routes the
    /// key here when focus is not in an editor.</summary>
    [RelayCommand] public async Task UndoAsync()
    {
        if (_undoStack.Count == 0) { StatusMessage = "Nothing to undo."; return; }
        var entry = _undoStack[^1];
        _undoStack.RemoveAt(_undoStack.Count - 1);
        OnPropertyChanged(nameof(CanUndo));
        bool ok;
        try { ok = await entry.TryUndoAsync(); } catch { ok = false; }
        if (ok) { await LoadAsync(); StatusMessage = $"Undid: {entry.Description}."; }
        else StatusMessage = "Could not undo: the data changed since that action.";
    }
    // ---- New run ----
    /// <summary>Starts a new run of the selected checklist: same rows,
    /// all unchecked, one transaction. Due dates carry only when the
    /// user opts in.</summary>
    public async Task StartNewRunAsync(bool carryDueDates)
    {
        if (SelectedList == null) return;
        var created = await new TemplateService(_data).StartNewRunAsync(SelectedList.Model, carryDueDates);
        var vm = WrapVm(created);
        Lists.Insert(0, vm);
        RefreshTags(); ApplyFilter();
        SelectedList = vm;
        StatusMessage = $"Started a new run: '{created.Title}'.";
    }
    // ---- Templates ----
    public bool CanSaveTemplate => SelectedList != null;
    public bool CanCreateFromTemplate => SelectedTemplate != null;
    public bool CanDeleteTemplate => SelectedTemplate != null;
    [RelayCommand] public async Task SaveSelectedAsTemplateAsync(string? name){ if(SelectedList==null) return; var t=await new TemplateService(_data).SaveAsTemplateAsync(SelectedList.Model, name ?? SelectedList.Title); Templates.Add(t); }
    [RelayCommand(CanExecute = nameof(CanCreateFromTemplate))] public async Task CreateFromSelectedTemplateAsync(){ if(SelectedTemplate==null) return; var list=await new TemplateService(_data).CreateFromTemplateAsync(SelectedTemplate); var vm=WrapVm(list); Lists.Insert(0,vm); RefreshTags(); ApplyFilter(); SelectedList=vm; }
    [RelayCommand(CanExecute = nameof(CanDeleteTemplate))] public async Task DeleteSelectedTemplateAsync(){ if(SelectedTemplate==null) return; await _data.DeleteTemplateAsync(SelectedTemplate.Id); Templates.Remove(SelectedTemplate); SelectedTemplate=null; }
}

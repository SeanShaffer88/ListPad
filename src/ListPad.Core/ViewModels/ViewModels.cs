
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
    public ListItem Model { get; }
    /// <summary>Raised after the item's tags change, so the owning list can
    /// persist them. Set by <see cref="ListViewModel"/>.</summary>
    public Action<ListItemViewModel>? TagsChanged { get; set; }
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
    partial void OnIsCheckedChanged(bool value){ Model.IsChecked=value; }
    partial void OnDueDateChanged(DateTime? value){ Model.DueDate=value; }
    partial void OnPriorityChanged(Priority value){ Model.Priority=value; }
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
    private ListItemViewModel Wrap(ListItem i){ var vm=new ListItemViewModel(i); vm.TagsChanged=OnItemTagsChanged; return vm; }
    private async void OnItemTagsChanged(ListItemViewModel item){ if(_data!=null && item.Id!=0) await _data.SaveItemAsync(item.Model); }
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
    [RelayCommand] public async Task DeleteItemAsync(ListItemViewModel? item){ if(item==null) return; Items.Remove(item); if(_data!=null && item.Id!=0) await _data.DeleteItemAsync(item.Id); OnPropertyChanged(nameof(ItemCount)); }
    [RelayCommand] public async Task MoveItemUpAsync(ListItemViewModel? item){ if(item==null) return; var idx=Items.IndexOf(item); if(idx<=0) return; Items.Move(idx,idx-1); await PersistOrderAsync(); }
    [RelayCommand] public async Task MoveItemDownAsync(ListItemViewModel? item){ if(item==null) return; var idx=Items.IndexOf(item); if(idx<0||idx>=Items.Count-1) return; Items.Move(idx,idx+1); await PersistOrderAsync(); }
    public async Task PersistOrderAsync(){ for(int i=0;i<Items.Count;i++) Items[i].Model.SortOrder=i; if(_data!=null && Model.Id!=0) await _data.ReorderItemsAsync(Model.Id, Items.Select(x=>x.Id).ToList()); }
}
public partial class MainViewModel : ObservableObject
{
    private readonly IDataService _data;
    public MainViewModel(IDataService data){ _data=data; FilteredLists.CollectionChanged += (_, _) => { OnPropertyChanged(nameof(HasLists)); OnPropertyChanged(nameof(IsFilteredEmpty)); }; Lists.CollectionChanged += (_, _) => OnPropertyChanged(nameof(IsCollectionEmpty)); }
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
    partial void OnSearchTextChanged(string value)=>ApplyFilter();
    partial void OnCurrentFilterChanged(SmartFilter value)=>ApplyFilter();
    partial void OnSelectedCategoryChanged(CategoryViewModel? value)=>ApplyFilter();
    partial void OnSelectedTagChanged(string? value)=>ApplyFilter();
    partial void OnIncludeArchivedChanged(bool value)=>ApplyFilter();
    partial void OnShowHiddenChanged(bool value)=>ApplyFilter();
    public async Task LoadAsync(){ Lists.Clear(); Categories.Clear(); Templates.Clear(); foreach(var c in await _data.GetCategoriesAsync()){ var vm=new CategoryViewModel(c); vm.Sync(); Categories.Add(vm);} foreach(var l in await _data.GetListsAsync(true)){ var vm=new ListViewModel(l,_data); var cat=Categories.FirstOrDefault(c=>c.Id==l.CategoryId); vm.CategoryColor=cat?.ColorHex; vm.CategoryName=cat?.Name; Lists.Add(vm); } foreach(var t in await _data.GetTemplatesAsync()) Templates.Add(t); RefreshTags(); ApplyFilter(); }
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
            Query: searching ? SearchText : null)).ToList();
        var ids = filtered.Select(x=>x.Id).ToHashSet();
        foreach(var vm in ListQuery.Sort(Lists.Where(x=>ids.Contains(x.Id)).Select(x=>x.Model)).Select(m=>Lists.First(x=>x.Model==m))) FilteredLists.Add(vm);
    }
    [RelayCommand] public async Task NewListAsync(){ var list=new PadList{Title="Untitled List",CategoryId=SelectedCategory?.Id}; await _data.SaveListAsync(list); var vm=new ListViewModel(list,_data); Lists.Insert(0,vm); ApplyFilter(); SelectedList=vm; }
    [RelayCommand(CanExecute = nameof(CanDeleteSelected))] public async Task DeleteSelectedAsync(){ if(SelectedList==null) return; await _data.DeleteListAsync(SelectedList.Id); Lists.Remove(SelectedList); SelectedList=null; RefreshTags(); ApplyFilter(); }
    [RelayCommand] public async Task ArchiveSelectedAsync(){ if(SelectedList==null) return; await _data.ArchiveListAsync(SelectedList.Id,true); SelectedList.IsArchived=true; ApplyFilter(); }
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
        var vm = new ListViewModel(await _data.GetListWithItemsAsync(list.Id) ?? list, _data);
        Lists.Insert(0, vm); RefreshTags(); ApplyFilter(); SelectedList = vm;
    }
    [RelayCommand] public void SetFilter(string? name){ if(Enum.TryParse<SmartFilter>(name,true,out var f)) CurrentFilter=f; }
    /// <summary>Ctrl+Shift+N: asks the shell to show the category dialog.</summary>
    [RelayCommand] public void NewCategory(){ CategoryCreationRequested?.Invoke(); }
    public async Task AddCategoryAsync(Category category){ await _data.SaveCategoryAsync(category); var vm=new CategoryViewModel(category); vm.Sync(); Categories.Add(vm); }
    /// <summary>Moves the selected list's item by one step (Ctrl+Up /
    /// Ctrl+Down). The shell passes the item focused in the detail pane.</summary>
    public async Task MoveSelectedItemAsync(ListItemViewModel? item, int delta){ if(SelectedList!=null) await SelectedList.MoveItemAsync(item, delta); }
    // ---- Templates ----
    public bool CanSaveTemplate => SelectedList != null;
    public bool CanCreateFromTemplate => SelectedTemplate != null;
    public bool CanDeleteTemplate => SelectedTemplate != null;
    [RelayCommand] public async Task SaveSelectedAsTemplateAsync(string? name){ if(SelectedList==null) return; var t=await new TemplateService(_data).SaveAsTemplateAsync(SelectedList.Model, name ?? SelectedList.Title); Templates.Add(t); }
    [RelayCommand(CanExecute = nameof(CanCreateFromTemplate))] public async Task CreateFromSelectedTemplateAsync(){ if(SelectedTemplate==null) return; var list=await new TemplateService(_data).CreateFromTemplateAsync(SelectedTemplate); var vm=new ListViewModel(list,_data); var cat=Categories.FirstOrDefault(c=>c.Id==list.CategoryId); vm.CategoryColor=cat?.ColorHex; vm.CategoryName=cat?.Name; Lists.Insert(0,vm); RefreshTags(); ApplyFilter(); SelectedList=vm; }
    [RelayCommand(CanExecute = nameof(CanDeleteTemplate))] public async Task DeleteSelectedTemplateAsync(){ if(SelectedTemplate==null) return; await _data.DeleteTemplateAsync(SelectedTemplate.Id); Templates.Remove(SelectedTemplate); SelectedTemplate=null; }
}

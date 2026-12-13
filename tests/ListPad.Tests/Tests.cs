
using ListPad.Core.Models;
using ListPad.Core.Services;
using ListPad.Core.ViewModels;
using Xunit;
namespace ListPad.Tests;
public class Fixture : IDisposable
{
    public string PathDb; public SqliteDataService Svc;
    public Fixture(){ PathDb = Path.Combine(Path.GetTempPath(), Guid.NewGuid()+".db"); Svc=new SqliteDataService(PathDb); Svc.InitializeAsync().GetAwaiter().GetResult(); }
    public void Dispose(){ try{File.Delete(PathDb);}catch{} }
}
public class DataTests : IClassFixture<Fixture>
{
    private readonly Fixture _f; public DataTests(Fixture f)=>_f=f;
    [Fact] public async Task CrudListAndItems(){ var l=await _f.Svc.SaveListAsync(new PadList{Title="Shopping"}); Assert.True(l.Id>0); var i=await _f.Svc.SaveItemAsync(new ListItem{ListId=l.Id,Text="Milk",SortOrder=0}); Assert.True(i.Id>0); var got=await _f.Svc.GetListWithItemsAsync(l.Id); Assert.Single(got!.Items); Assert.Equal("Milk",got.Items[0].Text); await _f.Svc.DeleteListAsync(l.Id); Assert.Null(await _f.Svc.GetListWithItemsAsync(l.Id)); }
    [Fact] public async Task EmptyTitleFallsBack(){ var l=await _f.Svc.SaveListAsync(new PadList{Title="  "}); Assert.Equal("Untitled List",l.Title); await _f.Svc.DeleteListAsync(l.Id); }
    [Fact] public async Task SearchFindsItemText(){ var l=await _f.Svc.SaveListAsync(new PadList{Title="Alpha"}); await _f.Svc.SaveItemAsync(new ListItem{ListId=l.Id,Text="NeedleHaystack"}); var r=await _f.Svc.SearchListsAsync("needle"); Assert.Contains(r,x=>x.Id==l.Id); await _f.Svc.DeleteListAsync(l.Id); }
    [Fact] public async Task CategoryDeleteReassigns(){ var c=await _f.Svc.SaveCategoryAsync(new Category{Name="Home"+Guid.NewGuid(),ColorHex="#FF0000"}); var l=await _f.Svc.SaveListAsync(new PadList{Title="CatList",CategoryId=c.Id}); await _f.Svc.DeleteCategoryAsync(c.Id); var got=await _f.Svc.GetListWithItemsAsync(l.Id); Assert.Null(got!.CategoryId); await _f.Svc.DeleteListAsync(l.Id); }
    [Fact] public async Task ArchiveFilter(){ var l=await _f.Svc.SaveListAsync(new PadList{Title="ArchMe"}); await _f.Svc.ArchiveListAsync(l.Id); var active=await _f.Svc.GetListsAsync(false); Assert.DoesNotContain(active,x=>x.Id==l.Id); var all=await _f.Svc.GetListsAsync(true); var filtered=ListQuery.ApplyFilter(all,SmartFilter.Archived); Assert.Contains(filtered,x=>x.Id==l.Id); await _f.Svc.DeleteListAsync(l.Id); }
    [Fact] public async Task ReorderItems(){ var l=await _f.Svc.SaveListAsync(new PadList{Title="Order"}); var a=await _f.Svc.SaveItemAsync(new ListItem{ListId=l.Id,Text="A",SortOrder=0}); var b=await _f.Svc.SaveItemAsync(new ListItem{ListId=l.Id,Text="B",SortOrder=1}); await _f.Svc.ReorderItemsAsync(l.Id,new[]{b.Id,a.Id}); var items=await _f.Svc.GetItemsAsync(l.Id); Assert.Equal("B",items[0].Text); await _f.Svc.DeleteListAsync(l.Id); }
}
public class QueryTests
{
    [Fact] public void PinnedFirstSort(){ var old=new PadList{Title="old",IsPinned=false,ModifiedAt=DateTime.UtcNow}; var pin=new PadList{Title="pin",IsPinned=true,ModifiedAt=DateTime.UtcNow.AddDays(-1)}; var sorted=ListQuery.Sort(new[]{old,pin}).ToList(); Assert.Equal("pin",sorted[0].Title); }
    [Fact] public void TodayFilter(){ var today=new PadList{Title="t",ModifiedAt=DateTime.UtcNow}; var y=new PadList{Title="y",ModifiedAt=DateTime.UtcNow.AddDays(-2)}; var r=ListQuery.ApplyFilter(new[]{today,y},SmartFilter.Today).ToList(); Assert.Single(r); }
    [Fact] public void MoveReorder(){ var items=new List<ListItem>{new(){Id=1,Text="a",SortOrder=0},new(){Id=2,Text="b",SortOrder=1}}; ListQuery.Move(items,2,-1); Assert.Equal(2,items.OrderBy(x=>x.SortOrder).First().Id); }
    [Fact] public void SettingsRoundTrip(){ var p=Path.Combine(Path.GetTempPath(),Guid.NewGuid()+".json"); new AppSettings{IsGridView=true,SchemaVersion=1}.Save(p); var s=AppSettings.Load(p); Assert.True(s.IsGridView); File.Delete(p); }
    [Fact] public void PortablePlainFolderUsesLocalData(){ var root=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root); File.WriteAllText(Path.Combine(root,"portable.txt"),""); try{ Assert.Equal(Path.Combine(root,"Data"), AppSettings.ResolveDataDirectory(root)); } finally{ Directory.Delete(root,true); } }
    [Fact] public void PortablePafLayoutUsesRootData(){ var root=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N")); var appDir=Path.Combine(root,"App","ListPad"); Directory.CreateDirectory(appDir); File.WriteAllText(Path.Combine(appDir,"portable.txt"),""); try{ Assert.Equal(Path.Combine(root,"Data"), AppSettings.ResolveDataDirectory(appDir)); } finally{ Directory.Delete(root,true); } }
    [Fact] public void NoPortableMarkerUsesLocalAppData(){ var root=Path.Combine(Path.GetTempPath(),Guid.NewGuid().ToString("N")); Directory.CreateDirectory(root); try{ var expected=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"ListPad"); Assert.Equal(expected, AppSettings.ResolveDataDirectory(root)); } finally{ Directory.Delete(root,true); } }
}
public class ViewModelTests : IClassFixture<Fixture>
{
    private readonly Fixture _f; public ViewModelTests(Fixture f)=>_f=f;
    [Fact] public async Task MainNewListAndToggle(){ var vm=new MainViewModel(_f.Svc); await vm.LoadAsync(); await vm.NewListAsync(); Assert.NotNull(vm.SelectedList); Assert.Contains(vm.Lists,x=>x.Title=="Untitled List"); vm.ToggleViewMode(); Assert.True(vm.IsGridView); await vm.DeleteSelectedAsync(); }
    [Fact] public async Task ListAddItem(){ var l=await _f.Svc.SaveListAsync(new PadList{Title="VMList"}); var vm=new ListViewModel(l,_f.Svc){NewItemText="Eggs"}; await vm.AddItemAsync(); Assert.Single(vm.Items); await _f.Svc.DeleteListAsync(l.Id); }
    [Fact] public void AddItemCommandNeedsText(){ var vm=new ListViewModel(new PadList{Title="Guards"}); Assert.False(vm.AddItemCommand.CanExecute(null)); vm.NewItemText="   "; Assert.False(vm.AddItemCommand.CanExecute(null)); vm.NewItemText="Eggs"; Assert.True(vm.AddItemCommand.CanExecute(null)); }
    [Fact] public async Task SelectionStateAndDeleteGuard(){ var vm=new MainViewModel(_f.Svc); await vm.LoadAsync(); vm.SelectedList=null; Assert.False(vm.HasSelectedList); Assert.False(vm.DeleteSelectedCommand.CanExecute(null)); await vm.NewListAsync(); Assert.True(vm.HasSelectedList); Assert.True(vm.HasLists); Assert.True(vm.DeleteSelectedCommand.CanExecute(null)); await vm.DeleteSelectedAsync(); Assert.False(vm.HasSelectedList); Assert.False(vm.DeleteSelectedCommand.CanExecute(null)); }
}

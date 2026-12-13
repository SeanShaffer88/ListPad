using System.IO;
using ListPad.Core.Models;
using ListPad.Core.Services;
using ListPad.Core.ViewModels;
using Xunit;

namespace ListPad.Tests;

/// <summary>Phase 3: linked checklists — edges, cycle guard, delete
/// semantics, progress, backup remap, hidden/archived rules.</summary>
public class Phase3Tests : IDisposable
{
    private readonly string _db = Path.Combine(Path.GetTempPath(), "listpad-p3-" + Guid.NewGuid().ToString("N") + ".db");
    private readonly SqliteDataService _svc;
    public Phase3Tests() { _svc = new SqliteDataService(_db); }
    public void Dispose() { try { File.Delete(_db); } catch { } }

    private async Task<(PadList List, ListItem Item)> ListWithItem(string title, string itemText)
    {
        var list = new PadList { Title = title };
        await _svc.SaveListAsync(list);
        var item = new ListItem { ListId = list.Id, Text = itemText };
        await _svc.SaveItemAsync(item);
        return (list, item);
    }

    [Fact]
    public async Task Convert_TurnsItemIntoLinkedChecklist()
    {
        var (list, item) = await ListWithItem("Trip", "Packing");
        var created = await _svc.ConvertItemToChecklistAsync(item.Id);
        Assert.Equal("Packing", created.Title);
        var items = await _svc.GetItemsAsync(list.Id);
        Assert.Equal(created.Id, items.Single().LinkedListId);
        // The item stays a normal row in its own list.
        Assert.Equal("Packing", items.Single().Text);
    }

    [Fact]
    public async Task Link_RejectsSelfAndCycles()
    {
        var (a, aItem) = await ListWithItem("A", "to B");
        var (b, bItem) = await ListWithItem("B", "to C");
        var (c, cItem) = await ListWithItem("C", "to A");
        await Assert.ThrowsAsync<InvalidOperationException>(() => _svc.LinkItemAsync(aItem.Id, a.Id));
        await _svc.LinkItemAsync(aItem.Id, b.Id);
        await _svc.LinkItemAsync(bItem.Id, c.Id);
        // C -> A would close the loop A -> B -> C -> A.
        await Assert.ThrowsAsync<InvalidOperationException>(() => _svc.LinkItemAsync(cItem.Id, a.Id));
        // The rejected edge was not written.
        Assert.Null((await _svc.GetItemsAsync(c.Id)).Single().LinkedListId);
    }

    [Fact]
    public async Task DeleteTarget_ClearsTheLinkButKeepsTheItem()
    {
        var (a, aItem) = await ListWithItem("A", "see B");
        var (b, _) = await ListWithItem("B", "x");
        await _svc.LinkItemAsync(aItem.Id, b.Id);
        await _svc.DeleteListAsync(b.Id);
        var item = (await _svc.GetItemsAsync(a.Id)).Single();
        Assert.Null(item.LinkedListId);
        Assert.Equal("see B", item.Text);
    }

    [Fact]
    public async Task Progress_CountsCheckedOfTotal()
    {
        var (_, item) = await ListWithItem("Trip", "Packing");
        var created = await _svc.ConvertItemToChecklistAsync(item.Id);
        await _svc.SaveItemAsync(new ListItem { ListId = created.Id, Text = "socks", IsChecked = true });
        await _svc.SaveItemAsync(new ListItem { ListId = created.Id, Text = "hat" });
        await _svc.SaveItemAsync(new ListItem { ListId = created.Id, Text = "coat" });
        var (done, total) = await _svc.GetLinkedProgressAsync(created.Id);
        Assert.Equal((1, 3), (done, total));
    }

    [Fact]
    public async Task BackupRoundTrip_RemapsLinksToNewIds()
    {
        var (a, aItem) = await ListWithItem("A", "see B");
        var (b, _) = await ListWithItem("B", "x");
        await _svc.LinkItemAsync(aItem.Id, b.Id);
        var backup = new BackupService(_svc);
        var path = Path.Combine(Path.GetTempPath(), "listpad-p3-" + Guid.NewGuid().ToString("N") + ".zip");
        try
        {
            await backup.ExportAsync(path, new AppSettings());
            var snap = backup.ReadAndValidate(path);
            var db2 = Path.Combine(Path.GetTempPath(), "listpad-p3b-" + Guid.NewGuid().ToString("N") + ".db");
            var svc2 = new SqliteDataService(db2);
            try
            {
                var report = await svc2.ReplaceAllAsync(snap);
                Assert.Equal(0, report.UnresolvedLinks);
                var lists = await svc2.GetListsAsync(true);
                var newA = lists.Single(l => l.Title == "A");
                var newB = lists.Single(l => l.Title == "B");
                var linked = (await svc2.GetItemsAsync(newA.Id)).Single();
                Assert.Equal(newB.Id, linked.LinkedListId);
            }
            finally { try { File.Delete(db2); } catch { } }
        }
        finally { try { File.Delete(path); } catch { } }
    }

    [Fact]
    public async Task Restore_WithMissingTarget_LeavesLinkOutAndReportsIt()
    {
        var (a, aItem) = await ListWithItem("A", "see B");
        var (b, _) = await ListWithItem("B", "x");
        await _svc.LinkItemAsync(aItem.Id, b.Id);
        // Hand-build a snapshot that holds A (with its edge) but not B.
        var full = await _svc.GetListWithItemsAsync(a.Id);
        var snap = new BackupSnapshot { Lists = new List<PadList> { full! } };
        var db2 = Path.Combine(Path.GetTempPath(), "listpad-p3c-" + Guid.NewGuid().ToString("N") + ".db");
        var svc2 = new SqliteDataService(db2);
        try
        {
            var report = await svc2.ReplaceAllAsync(snap);
            Assert.Equal(1, report.UnresolvedLinks);
            Assert.Contains(report.Notes, n => n.Contains("see B"));
            var newA = (await svc2.GetListsAsync(true)).Single();
            Assert.Null((await svc2.GetItemsAsync(newA.Id)).Single().LinkedListId);
        }
        finally { try { File.Delete(db2); } catch { } }
    }

    [Fact]
    public async Task OpenLinked_HiddenTargetStaysHidden()
    {
        var (a, aItem) = await ListWithItem("A", "see B");
        var (b, _) = await ListWithItem("B", "x");
        await _svc.LinkItemAsync(aItem.Id, b.Id);
        await _svc.HideListAsync(b.Id, true);
        var vm = new MainViewModel(_svc);
        await vm.LoadAsync();
        var itemVm = vm.Lists.SelectMany(l => l.Items).Single(i => i.Id == aItem.Id);
        vm.OpenLinked(itemVm);
        Assert.NotEqual(b.Id, vm.SelectedList?.Id);
        Assert.Contains("hidden", vm.StatusMessage, StringComparison.OrdinalIgnoreCase);
        vm.ShowHidden = true;
        vm.OpenLinked(itemVm);
        Assert.Equal(b.Id, vm.SelectedList?.Id);
    }

    [Fact]
    public async Task LinkChip_ShowsTargetProgress()
    {
        var (_, item) = await ListWithItem("Trip", "Packing");
        var vm = new MainViewModel(_svc);
        await vm.LoadAsync();
        var itemVm = vm.Lists.SelectMany(l => l.Items).Single(i => i.Id == item.Id);
        await vm.TurnIntoChecklistAsync(itemVm);
        var created = vm.Lists.Single(l => l.Title == "Packing");
        await _svc.SaveItemAsync(new ListItem { ListId = created.Id, Text = "socks", IsChecked = true });
        await _svc.SaveItemAsync(new ListItem { ListId = created.Id, Text = "hat" });
        await vm.RefreshLinksAsync();
        Assert.Equal("Packing", itemVm.LinkedListTitle);
        Assert.Equal("1 of 2 done", itemVm.LinkedProgressText);
    }
}

/// <summary>Phase 3 shell integrity.</summary>
public class Phase3ShellIntegrityTests
{
    private static string RepoFile(string rel)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "ListPad.sln"))) dir = dir.Parent;
        Assert.NotNull(dir);
        var path = Path.Combine(dir!.FullName, rel.Replace('/', Path.DirectorySeparatorChar));
        Assert.True(File.Exists(path), "Missing file: " + rel);
        return File.ReadAllText(path);
    }

    [Fact]
    public void Editor_HasLinkChipArchivedBannerAndLinkDialog()
    {
        var editor = RepoFile("src/ListPad/Views/ChecklistEditor.xaml");
        Assert.Contains("LinkedListTitle", editor);
        Assert.Contains("OpenLinked_Click", editor);
        Assert.Contains("read-only", editor);
        Assert.Contains("UnarchiveSelectedCommand", editor);
        var dlg = RepoFile("src/ListPad/Views/LinkDialog.xaml");
        Assert.Contains("Turn into a new checklist", dlg);
    }
}

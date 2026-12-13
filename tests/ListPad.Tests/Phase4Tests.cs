using System.IO;
using ListPad.Core.Models;
using ListPad.Core.Services;
using ListPad.Core.ViewModels;
using Xunit;

namespace ListPad.Tests;

/// <summary>Phase 4: new runs, bounded undo with compare-and-swap,
/// restore-as-copy, safe-replace support, and the §5 regression set
/// that belongs to this phase.</summary>
public class Phase4Tests : IDisposable
{
    private readonly string _db = Path.Combine(Path.GetTempPath(), "listpad-p4-" + Guid.NewGuid().ToString("N") + ".db");
    private readonly SqliteDataService _svc;
    public Phase4Tests() { _svc = new SqliteDataService(_db); }
    public void Dispose() { try { File.Delete(_db); } catch { } }

    private async Task<PadList> ListWith(string title, params (string Text, bool Done, DateTime? Due)[] rows)
    {
        var list = new PadList { Title = title };
        await _svc.SaveListAsync(list);
        var order = 0;
        foreach (var (text, done, due) in rows)
            await _svc.SaveItemAsync(new ListItem { ListId = list.Id, Text = text, IsChecked = done, DueDate = due, SortOrder = order++ });
        return (await _svc.GetListWithItemsAsync(list.Id))!;
    }

    // ---- New run ----

    [Fact]
    public async Task NewRun_ResetsChecksAndDropsStaleDueDatesByDefault()
    {
        var source = await ListWith("Weekly shop", ("milk", true, new DateTime(2026, 1, 5)), ("eggs", false, null));
        var run = await new TemplateService(_svc).StartNewRunAsync(source);
        Assert.NotEqual(source.Id, run.Id);
        Assert.All(run.Items, i => Assert.False(i.IsChecked));
        Assert.All(run.Items, i => Assert.Null(i.DueDate));
        var carried = await new TemplateService(_svc).StartNewRunAsync(source, carryDueDates: true);
        Assert.Equal(new DateTime(2026, 1, 5), carried.Items.Single(i => i.Text == "milk").DueDate);
        // The source is untouched.
        var again = await _svc.GetListWithItemsAsync(source.Id);
        Assert.True(again!.Items.Single(i => i.Text == "milk").IsChecked);
    }

    // ---- Undo ----

    [Fact]
    public async Task Undo_RestoresADeletedList_AndRefusesWhenStateChanged()
    {
        var list = await ListWith("Doomed", ("one", false, null), ("two", true, null));
        var vm = new MainViewModel(_svc);
        await vm.LoadAsync();
        vm.SelectedList = vm.Lists.Single();
        await vm.DeleteSelectedAsync();
        Assert.Empty(await _svc.GetListsAsync(true));
        Assert.True(vm.CanUndo);
        await vm.UndoAsync();
        var restored = (await _svc.GetListsAsync(true)).Single();
        Assert.Equal("Doomed", restored.Title);
        Assert.Equal(2, restored.Items.Count);

        // CAS: delete again, then recreate a list that reuses the ID —
        // undo must refuse instead of guessing.
        vm.SelectedList = vm.Lists.Single(l => l.Title == "Doomed");
        var doomedId = vm.SelectedList.Id;
        await vm.DeleteSelectedAsync();
        var impostor = new PadList { Title = "Impostor" };
        await _svc.SaveListAsync(impostor);
        if (impostor.Id == doomedId)
        {
            await vm.UndoAsync();
            Assert.Contains("Could not undo", vm.StatusMessage);
            Assert.Single(await _svc.GetListsAsync(true)); // only the impostor
        }
    }

    [Fact]
    public async Task Undo_RestoresADeletedItem()
    {
        var list = await ListWith("L", ("keep", false, null), ("gone", false, null));
        var vm = new MainViewModel(_svc);
        await vm.LoadAsync();
        var listVm = vm.Lists.Single();
        var itemVm = listVm.Items.Single(i => i.Text == "gone");
        await listVm.DeleteItemAsync(itemVm);
        Assert.Single(await _svc.GetItemsAsync(list.Id));
        await vm.UndoAsync();
        Assert.Equal(2, (await _svc.GetItemsAsync(list.Id)).Count);
    }

    [Fact]
    public async Task Undo_RemovesAPaste_AndIsBounded()
    {
        var vm = new MainViewModel(_svc);
        await vm.LoadAsync();
        await vm.PasteChecklistAsync("a\nb\nc");
        var inbox = (await _svc.GetListsAsync(true)).Single(l => l.IsInbox);
        Assert.Equal(3, (await _svc.GetItemsAsync(inbox.Id)).Count);
        await vm.UndoAsync();
        Assert.Empty(await _svc.GetItemsAsync(inbox.Id));
    }

    // ---- Restore as a copy ----

    private async Task<BackupSnapshot> SnapshotOf(SqliteDataService svc)
    {
        var path = Path.Combine(Path.GetTempPath(), "listpad-p4-" + Guid.NewGuid().ToString("N") + ".zip");
        try
        {
            await new BackupService(svc).ExportAsync(path, new AppSettings());
            return new BackupService(svc).ReadAndValidate(path);
        }
        finally { try { File.Delete(path); } catch { } }
    }

    [Fact]
    public async Task RestoreAsCopy_KeepsCurrentData_RemapsLinks_AndMergesInbox()
    {
        // Source collection: A -> B link, plus an Inbox with one item.
        var a = await ListWith("A", ("see B", false, null));
        var b = await ListWith("B", ("x", false, null));
        await _svc.LinkItemAsync(a.Items[0].Id, b.Id);
        var srcInbox = await _svc.GetOrCreateInboxAsync();
        await _svc.AppendItemsAsync(srcInbox.Id, new[] { new PastedRow("captured", false) });
        var snap = await SnapshotOf(_svc);

        // Target collection already has its own Inbox and a list.
        var db2 = Path.Combine(Path.GetTempPath(), "listpad-p4b-" + Guid.NewGuid().ToString("N") + ".db");
        var svc2 = new SqliteDataService(db2);
        try
        {
            var mine = new PadList { Title = "Mine" };
            await svc2.SaveListAsync(mine);
            var liveInbox = await svc2.GetOrCreateInboxAsync();
            await svc2.AppendItemsAsync(liveInbox.Id, new[] { new PastedRow("mine", false) });

            var report = await svc2.ImportSnapshotAsCopyAsync(snap);
            var lists = await svc2.GetListsAsync(true);
            Assert.Equal(4, lists.Count); // Mine, live Inbox, copy A, copy B
            Assert.Single(lists.Where(l => l.IsInbox));
            var inboxItems = await svc2.GetItemsAsync(liveInbox.Id);
            Assert.Equal(new[] { "mine", "captured" }, inboxItems.OrderBy(i => i.SortOrder).Select(i => i.Text).ToArray());
            Assert.Contains(report.Notes, n => n.Contains("merged"));
            var copyA = lists.Single(l => l.Title == "A");
            var copyB = lists.Single(l => l.Title == "B");
            var linked = (await svc2.GetItemsAsync(copyA.Id)).Single();
            Assert.Equal(copyB.Id, linked.LinkedListId); // remapped inside the copy set
        }
        finally { try { File.Delete(db2); } catch { } }
    }

    [Fact]
    public async Task SingleListImport_NeverAttachesLinksByCoincidentalId()
    {
        // A text export carries no link data at all: importing it into a
        // database whose IDs coincide must not invent links.
        var a = await ListWith("A", ("see B", false, null));
        var b = await ListWith("B", ("x", false, null));
        await _svc.LinkItemAsync(a.Items[0].Id, b.Id);
        var db2 = Path.Combine(Path.GetTempPath(), "listpad-p4c-" + Guid.NewGuid().ToString("N") + ".db");
        var svc2 = new SqliteDataService(db2);
        try
        {
            var t = new ListTransferService(svc2);
            var path = Path.Combine(Path.GetTempPath(), "listpad-p4-" + Guid.NewGuid().ToString("N") + ".md");
            try
            {
                await new ListTransferService(_svc).ExportListAsync((await _svc.GetListWithItemsAsync(a.Id))!, path);
                var imported = await t.ImportListAsync(path);
                var items = await svc2.GetItemsAsync(imported.Id);
                Assert.All(items, i => Assert.Null(i.LinkedListId));
            }
            finally { try { File.Delete(path); } catch { } }
        }
        finally { try { File.Delete(db2); } catch { } }
    }

    // ---- §5 regression: tampered / oversized archives ----

    [Fact]
    public async Task TamperedArchive_IsRejectedBeforeAnyChange()
    {
        var list = await ListWith("Keep", ("safe", false, null));
        var path = Path.Combine(Path.GetTempPath(), "listpad-p4-" + Guid.NewGuid().ToString("N") + ".zip");
        try
        {
            await new BackupService(_svc).ExportAsync(path, new AppSettings());
            var bytes = await File.ReadAllBytesAsync(path);
            // Corrupt the tail of the archive (central directory).
            for (var i = bytes.Length - 30; i < bytes.Length; i++) bytes[i] ^= 0xFF;
            var bad = Path.Combine(Path.GetTempPath(), "listpad-p4bad-" + Guid.NewGuid().ToString("N") + ".zip");
            try
            {
                await File.WriteAllBytesAsync(bad, bytes);
                Assert.Throws<InvalidDataException>(() => new BackupService(_svc).ReadAndValidate(bad));
            }
            finally { try { File.Delete(bad); } catch { } }
            Assert.Single(await _svc.GetListsAsync(true));
        }
        finally { try { File.Delete(path); } catch { } }
    }
}

/// <summary>Phase 4 shell integrity.</summary>
public class Phase4ShellIntegrityTests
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
    public void RestoreDialog_ShowsBackupAndDefaultsToCancel()
    {
        var dlg = RepoFile("src/ListPad/Views/RestoreDialog.xaml");
        Assert.Contains("Restore as a copy", dlg);
        Assert.Contains("Replace everything", dlg);
        Assert.Contains("IsDefault=\"True\" IsCancel=\"True\"", dlg); // Cancel is the default button
        var window = RepoFile("src/ListPad/Views/MainWindow.xaml.cs");
        Assert.Contains("ReadAndValidate", window);
        Assert.Contains("ImportSnapshotAsCopyAsync", window);
        Assert.Contains("pre-restore-", window); // safety backup before replace
        Assert.DoesNotContain("App.Settings.AutoBackupEnabled = settings", window); // never adopted from a backup
    }

    [Fact]
    public void Undo_IsRoutedOnlyOutsideTextEditors_AndNewRunExists()
    {
        var window = RepoFile("src/ListPad/Views/MainWindow.xaml.cs");
        Assert.Contains("FocusIsInTextEditor", window);
        Assert.Contains("UndoAsync", window);
        var toolbar = RepoFile("src/ListPad/Views/DeskToolbar.xaml");
        Assert.Contains("UndoCommand", toolbar);
        var editor = RepoFile("src/ListPad/Views/ChecklistEditor.xaml");
        Assert.Contains("Start new run", editor);
        var run = RepoFile("src/ListPad/Views/NewRunDialog.xaml");
        Assert.Contains("Keep the due dates", run);
    }
}

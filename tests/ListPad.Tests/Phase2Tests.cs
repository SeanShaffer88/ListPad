using System.IO;
using ListPad.Core.Models;
using ListPad.Core.Services;
using ListPad.Core.ViewModels;
using Xunit;

namespace ListPad.Tests;

/// <summary>Phase 2: paste rules, Inbox, civil dates, Due, search rows,
/// saved views, item-edit persistence. Synthetic data only.</summary>
public class Phase2Tests : IDisposable
{
    private readonly string _db = Path.Combine(Path.GetTempPath(), "listpad-p2-" + Guid.NewGuid().ToString("N") + ".db");
    private readonly SqliteDataService _svc;
    private readonly FixedClock _clock = new(new DateTimeOffset(2026, 3, 10, 12, 0, 0, TimeSpan.Zero));

    /// <summary>A fixed TimeProvider (no test-package dependency).</summary>
    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
    // A fixed zone 5 hours behind UTC: local date 2026-03-10 at 12:00Z.
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.CreateCustomTimeZone("t", TimeSpan.FromHours(-5), "t", "t");

    public Phase2Tests() { _svc = new SqliteDataService(_db, SchemaMigrations.All, _clock); }
    public void Dispose() { try { File.Delete(_db); } catch { } }

    // ---- DeskRules / paste ----

    [Fact]
    public void ParsePaste_KeepsOrderChecksAndInteriorSpacing()
    {
        var rows = DeskRules.ParsePaste("first\n- [x] done one\n- [ ] open  spaced\n\nlast");
        Assert.Equal(4, rows.Count);
        Assert.Equal(("first", false), (rows[0].Text, rows[0].IsChecked));
        Assert.Equal(("done one", true), (rows[1].Text, rows[1].IsChecked));
        Assert.Equal(("open  spaced", false), (rows[2].Text, rows[2].IsChecked));
        Assert.Equal("last", rows[3].Text);
    }

    [Fact]
    public void ParsePaste_RejectsOversizedInput()
    {
        Assert.Throws<InvalidDataException>(() => DeskRules.ParsePaste(new string('x', 300_000)));
        Assert.Throws<InvalidDataException>(() => DeskRules.ParsePaste(string.Join("\n", Enumerable.Repeat("a", 1001))));
    }

    [Fact]
    public async Task Paste_AppendsAtomicallyToInbox_AndFailedPasteAddsNothing()
    {
        var vm = new MainViewModel(_svc, _clock, Zone);
        await vm.LoadAsync();
        var added = await vm.PasteChecklistAsync("milk\n- [x] eggs");
        Assert.Equal(2, added);
        var inbox = (await _svc.GetListsAsync(true)).Single(l => l.IsInbox);
        var items = await _svc.GetItemsAsync(inbox.Id);
        Assert.Equal(new[] { "milk", "eggs" }, items.Select(i => i.Text).ToArray());
        Assert.True(items[1].IsChecked);

        var before = items.Count;
        var bad = await vm.PasteChecklistAsync(new string('x', 300_000));
        Assert.Equal(0, bad);
        Assert.Equal(before, (await _svc.GetItemsAsync(inbox.Id)).Count);
        Assert.False(string.IsNullOrEmpty(vm.StatusMessage));
    }

    [Fact]
    public async Task Inbox_IsCreatedLazily_AndOnlyOnce()
    {
        Assert.Empty(await _svc.GetListsAsync(true)); // nothing at startup
        var a = await _svc.GetOrCreateInboxAsync();
        var b = await _svc.GetOrCreateInboxAsync();
        Assert.Equal(a.Id, b.Id);
        Assert.Single((await _svc.GetListsAsync(true)).Where(l => l.IsInbox));
        // A user list titled "Inbox" is not the Inbox.
        var userList = new PadList { Title = "Inbox" };
        await _svc.SaveListAsync(userList);
        Assert.False((await _svc.GetListWithItemsAsync(userList.Id))!.IsInbox);
        Assert.Equal(2, (await _svc.GetListsAsync(true)).Count(l => l.Title == "Inbox"));
    }

    [Fact]
    public async Task AppendItems_RollsBackWhenTheListIsGone()
    {
        await Assert.ThrowsAnyAsync<Exception>(() =>
            _svc.AppendItemsAsync(99999, new[] { new PastedRow("x", false) }));
    }

    // ---- Civil dates ----

    [Fact]
    public void EditedToday_UsesLocalDateNotUtcDate()
    {
        // 2026-03-10 04:30 UTC is 2026-03-09 23:30 at UTC-5: edited
        // "yesterday" locally even though the UTC date is the 10th.
        var modified = new DateTime(2026, 3, 10, 4, 30, 0, DateTimeKind.Utc);
        Assert.False(DeskRules.EditedOn(modified, new DateOnly(2026, 3, 10), Zone));
        Assert.True(DeskRules.EditedOn(modified, new DateOnly(2026, 3, 9), Zone));
        Assert.Equal(new DateOnly(2026, 3, 10), DeskRules.LocalToday(_clock, Zone));
    }

    [Fact]
    public async Task DueQuery_GroupsOverdueAndToday_AndSkipsDoneHiddenArchived()
    {
        var list = new PadList { Title = "Work" };
        await _svc.SaveListAsync(list);
        async Task Add(string text, DateTime? due, bool done = false)
        {
            var it = new ListItem { ListId = list.Id, Text = text, DueDate = due, IsChecked = done };
            await _svc.SaveItemAsync(it);
        }
        await Add("old", new DateTime(2026, 3, 8));
        await Add("today", new DateTime(2026, 3, 10));
        await Add("future", new DateTime(2026, 3, 12));
        await Add("done old", new DateTime(2026, 3, 1), done: true);
        await Add("no date", null);
        var hidden = new PadList { Title = "Secret", IsHidden = true };
        await _svc.SaveListAsync(hidden);
        await _svc.SaveItemAsync(new ListItem { ListId = hidden.Id, Text = "hidden due", DueDate = new DateTime(2026, 3, 9) });

        var full = await _svc.GetListWithItemsAsync(list.Id);
        var hiddenFull = await _svc.GetListWithItemsAsync(hidden.Id);
        var rows = DueQuery.Build(new[] { full!, hiddenFull! }, new DateOnly(2026, 3, 10));
        Assert.Equal(new[] { "old", "today" }, rows.Select(r => r.Item.Text).ToArray());
        Assert.True(rows[0].IsOverdue);
        Assert.False(rows[1].IsOverdue);
        Assert.Equal("Overdue", rows[0].GroupName);
        Assert.Equal("Due today", rows[1].GroupName);
        var withHidden = DueQuery.Build(new[] { full!, hiddenFull! }, new DateOnly(2026, 3, 10), includeHidden: true);
        Assert.Equal(3, withHidden.Count);
    }

    // ---- Search rows ----

    [Fact]
    public async Task Search_ProducesItemRows_AndOpenRowFocusesTheExactItem()
    {
        var list = new PadList { Title = "Groceries" };
        await _svc.SaveListAsync(list);
        await _svc.SaveItemAsync(new ListItem { ListId = list.Id, Text = "oat milk" });
        await _svc.SaveItemAsync(new ListItem { ListId = list.Id, Text = "bread" });
        var vm = new MainViewModel(_svc, _clock, Zone);
        await vm.LoadAsync();
        vm.SearchText = "milk";
        Assert.Contains(vm.SearchRows, r => r.IsItemRow && r.Snippet == "oat milk");
        Assert.DoesNotContain(vm.SearchRows, r => !r.IsItemRow); // title does not contain "milk"
        (ListViewModel, int?)? focus = null;
        vm.ItemFocusRequested += (l, id) => focus = (l, id);
        var row = vm.SearchRows.Single(r => r.IsItemRow);
        vm.OpenRow(row.ListId, row.ItemId);
        Assert.NotNull(focus);
        Assert.Equal(row.ItemId, focus!.Value.Item2);
        // Deleted item falls back to the list with a note.
        vm.OpenRow(list.Id, 424242);
        Assert.False(string.IsNullOrEmpty(vm.StatusMessage));
    }

    // ---- Saved views ----

    [Fact]
    public async Task SavedView_RoundTrips_AndMissingCategoryDoesNotWiden()
    {
        var cat = new Category { Name = "Home", ColorHex = "#FF0000" };
        await _svc.SaveCategoryAsync(cat);
        var vm = new MainViewModel(_svc, _clock, Zone);
        await vm.LoadAsync();
        vm.SelectedCategory = vm.Categories.First(c => c.Model.Id == cat.Id);
        var view = await vm.SaveCurrentViewAsync("Home only");
        Assert.Single(await _svc.GetSavedViewsAsync());

        var vm2 = new MainViewModel(_svc, _clock, Zone);
        await vm2.LoadAsync();
        vm2.ApplySavedView(vm2.SavedViews.Single());
        Assert.Equal(cat.Id, vm2.SelectedCategory?.Model.Id);

        // Category deleted behind the view's back: apply refuses.
        await _svc.DeleteCategoryAsync(cat.Id);
        var vm3 = new MainViewModel(_svc, _clock, Zone);
        await vm3.LoadAsync();
        vm3.ApplySavedView(view);
        Assert.Null(vm3.SelectedCategory);
        Assert.Contains("no longer exists", vm3.StatusMessage);
    }

    [Fact]
    public async Task BackupV3_RoundTripsInboxFlagAndSavedViews()
    {
        var vm = new MainViewModel(_svc, _clock, Zone);
        await vm.LoadAsync();
        await vm.PasteChecklistAsync("captured");
        await vm.SaveCurrentViewAsync("Everything");
        var backup = new BackupService(_svc);
        var path = Path.Combine(Path.GetTempPath(), "listpad-p2-" + Guid.NewGuid().ToString("N") + ".zip");
        try
        {
            await backup.ExportAsync(path, new AppSettings());
            var snap = backup.ReadAndValidate(path);
            Assert.Equal(3, snap.SchemaVersion);
            Assert.Contains(snap.Lists, l => l.IsInbox);
            Assert.Single(snap.SavedViews);

            var db2 = Path.Combine(Path.GetTempPath(), "listpad-p2b-" + Guid.NewGuid().ToString("N") + ".db");
            var svc2 = new SqliteDataService(db2, SchemaMigrations.All, _clock);
            try
            {
                await svc2.ReplaceAllAsync(snap);
                Assert.Single((await svc2.GetListsAsync(true)).Where(l => l.IsInbox));
                Assert.Single(await svc2.GetSavedViewsAsync());
            }
            finally { try { File.Delete(db2); } catch { } }
        }
        finally { try { File.Delete(path); } catch { } }
    }

    // ---- Item edit persistence ----

    [Fact]
    public async Task ItemCheck_PersistsThroughTheViewModel()
    {
        var list = new PadList { Title = "T" };
        await _svc.SaveListAsync(list);
        await _svc.SaveItemAsync(new ListItem { ListId = list.Id, Text = "row" });
        var vm = new MainViewModel(_svc, _clock, Zone);
        await vm.LoadAsync();
        var item = vm.Lists.Single().Items.Single();
        item.IsChecked = true;
        // OnItemEdited is async void; give the save a moment.
        for (var i = 0; i < 50 && !(await _svc.GetItemsAsync(list.Id)).Single().IsChecked; i++)
            await Task.Delay(20);
        Assert.True((await _svc.GetItemsAsync(list.Id)).Single().IsChecked);
    }
}

/// <summary>Phase 2 shell integrity: the XAML-level contract for Due,
/// saved views, search rows, paste, and the item due-date picker.</summary>
public class Phase2ShellIntegrityTests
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
    public void Rail_HasEditedTodayDueAndSavedViews()
    {
        var rail = RepoFile("src/ListPad/Views/DeskRail.xaml");
        Assert.Contains("Edited today", rail);
        Assert.Contains("ShowDueCommand", rail);
        Assert.Contains("SavedViews", rail);
        Assert.Contains("SaveCurrentViewAsync", RepoFile("src/ListPad/Views/DeskRail.xaml.cs"));
    }

    [Fact]
    public void Shelf_HasSearchRowsDueRowsStatusAndPaste()
    {
        var shelf = RepoFile("src/ListPad/Views/CardShelf.xaml");
        Assert.Contains("SearchRows", shelf);
        Assert.Contains("DueRows", shelf);
        Assert.Contains("StatusMessage", shelf);
        Assert.Contains("Paste_Click", shelf);
        var cs = RepoFile("src/ListPad/Views/CardShelf.xaml.cs");
        Assert.Contains("OpenRow", cs);
    }

    [Fact]
    public void Editor_HasDueDatePickerAndTextCommit_AndPasteDialogIsExplicit()
    {
        var editor = RepoFile("src/ListPad/Views/ChecklistEditor.xaml");
        Assert.Contains("DatePicker", editor);
        Assert.Contains("DueDate", editor);
        Assert.Contains("ItemText_LostFocus", editor);
        var dlg = RepoFile("src/ListPad/Views/PasteDialog.xaml.cs");
        Assert.Contains("Clipboard.GetText", dlg); // only behind the dialog's own button
        var window = RepoFile("src/ListPad/Views/MainWindow.xaml.cs");
        Assert.DoesNotContain("Clipboard", window.Replace("OpenPasteDialog", ""));
    }
}

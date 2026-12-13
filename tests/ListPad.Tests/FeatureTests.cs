using System.IO.Compression;
using System.Text.Json;
using ListPad.Core.Models;
using ListPad.Core.Services;
using ListPad.Core.ViewModels;
using Microsoft.Data.Sqlite;
using Xunit;
namespace ListPad.Tests;

/// <summary>Fresh temp database per test class instance helper.</summary>
public sealed class TempDb : IDisposable
{
    public string Dir { get; }
    public string DbPath { get; }
    public SqliteDataService Svc { get; }
    public TempDb()
    {
        Dir = Path.Combine(Path.GetTempPath(), "listpad-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Dir);
        DbPath = Path.Combine(Dir, "listpad.db");
        Svc = new SqliteDataService(DbPath);
        Svc.InitializeAsync().GetAwaiter().GetResult();
    }
    public void Dispose() { try { Directory.Delete(Dir, true); } catch { } }
}

public class MigrationTests
{
    private static string CreateLegacyDb(string dir, int version, bool withHidden)
    {
        var path = Path.Combine(dir, "legacy.db");
        using var c = new SqliteConnection($"Data Source={path}");
        c.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = @"
CREATE TABLE Categories(Id INTEGER PRIMARY KEY AUTOINCREMENT, Name TEXT NOT NULL, ColorHex TEXT NOT NULL DEFAULT '#DC2645');
CREATE TABLE Lists(Id INTEGER PRIMARY KEY AUTOINCREMENT, Title TEXT NOT NULL, Description TEXT, CategoryId INTEGER, IsPinned INTEGER NOT NULL DEFAULT 0, IsArchived INTEGER NOT NULL DEFAULT 0, CreatedAt TEXT NOT NULL, ModifiedAt TEXT NOT NULL" + (withHidden ? ", IsHidden INTEGER NOT NULL DEFAULT 0" : "") + @");
CREATE TABLE ListItems(Id INTEGER PRIMARY KEY AUTOINCREMENT, ListId INTEGER NOT NULL, Text TEXT NOT NULL, IsChecked INTEGER NOT NULL DEFAULT 0, SortOrder INTEGER NOT NULL DEFAULT 0, DueDate TEXT, Priority INTEGER NOT NULL DEFAULT 1);
INSERT INTO Lists(Title, CreatedAt, ModifiedAt" + (withHidden ? ", IsHidden" : "") + @") VALUES('Legacy List', '2026-01-01T00:00:00.0000000Z', '2026-01-01T00:00:00.0000000Z'" + (withHidden ? ", 1" : "") + @");
INSERT INTO ListItems(ListId, Text, SortOrder) VALUES(1, 'Legacy Item', 0);
PRAGMA user_version=" + version + ";";
        cmd.ExecuteNonQuery();
        return path;
    }
    private static int UserVersion(string path)
    {
        using var c = new SqliteConnection($"Data Source={path}");
        c.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "PRAGMA user_version;";
        return Convert.ToInt32(cmd.ExecuteScalar());
    }

    [Fact]
    public async Task V1DatabaseUpgradesToCurrentAndKeepsData()
    {
        using var t = new TempDb();
        var path = CreateLegacyDb(t.Dir, 1, withHidden: false);
        var svc = new SqliteDataService(path);
        await svc.InitializeAsync();
        Assert.Equal(SchemaMigrations.CurrentVersion, UserVersion(path));
        var lists = await svc.GetListsAsync(true);
        var legacy = Assert.Single(lists);
        Assert.Equal("Legacy List", legacy.Title);
        Assert.False(legacy.IsHidden);
        Assert.Equal("Legacy Item", Assert.Single(legacy.Items).Text);
        Assert.True(File.Exists(path + ".pre-migration-v1.bak"), "pre-migration safety copy written");
    }

    [Fact]
    public async Task V2DatabaseUpgradesAndKeepsHiddenFlag()
    {
        using var t = new TempDb();
        var path = CreateLegacyDb(t.Dir, 2, withHidden: true);
        var svc = new SqliteDataService(path);
        await svc.InitializeAsync();
        Assert.Equal(SchemaMigrations.CurrentVersion, UserVersion(path));
        var lists = await svc.GetListsAsync(true);
        Assert.True(Assert.Single(lists).IsHidden);
    }

    [Fact]
    public async Task FailedMigrationLeavesDatabaseUntouched()
    {
        using var t = new TempDb();
        var path = CreateLegacyDb(t.Dir, 2, withHidden: true);
        var steps = new List<MigrationStep>
        {
            new(3, "Boom", async c =>
            {
                await SchemaMigrationsTestHooks.Exec(c, "CREATE TABLE ShouldNotExist(Id INTEGER);");
                throw new InvalidOperationException("simulated migration failure");
            }),
        };
        var svc = new SqliteDataService(path, steps);
        await Assert.ThrowsAsync<InvalidOperationException>(() => svc.InitializeAsync());
        Assert.Equal(2, UserVersion(path));
        using var c = new SqliteConnection($"Data Source={path}");
        c.Open();
        using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE name='ShouldNotExist';";
        Assert.Equal(0, Convert.ToInt32(cmd.ExecuteScalar()));
        cmd.CommandText = "SELECT Title FROM Lists;";
        Assert.Equal("Legacy List", (string)cmd.ExecuteScalar()!);
    }
}

/// <summary>Small hook so the failure test can run SQL inside a step.</summary>
internal static class SchemaMigrationsTestHooks
{
    public static async Task Exec(SqliteConnection c, string sql)
    {
        await using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        await cmd.ExecuteNonQueryAsync();
    }
}

public class TagTests : IDisposable
{
    private readonly TempDb _t = new();
    public void Dispose() => _t.Dispose();

    [Fact]
    public async Task ListAndItemTagsRoundTrip()
    {
        var l = await _t.Svc.SaveListAsync(new PadList { Title = "Tagged", Tags = new List<string> { "Work", "urgent", "WORK" } });
        Assert.Equal(new[] { "Work", "urgent" }, l.Tags); // de-duped, case kept
        var i = await _t.Svc.SaveItemAsync(new ListItem { ListId = l.Id, Text = "Do it", Tags = new List<string> { "home" } });
        var got = await _t.Svc.GetListWithItemsAsync(l.Id);
        Assert.Equal(new[] { "Work", "urgent" }, got!.Tags);
        Assert.Equal(new[] { "home" }, Assert.Single(got.Items).Tags);
        Assert.Equal(i.Id, got.Items[0].Id);
    }

    [Fact]
    public void TagFilterMatchesListOrItemTags()
    {
        var a = new PadList { Title = "A", Tags = new List<string> { "work" } };
        var b = new PadList { Title = "B", Items = new List<ListItem> { new() { Text = "x", Tags = new List<string> { "Work" } } } };
        var c = new PadList { Title = "C", Tags = new List<string> { "home" } };
        var r = ListQuery.Filter(new[] { a, b, c }, new ListQuery.FilterOptions(Tag: "work")).ToList();
        Assert.Equal(new[] { "A", "B" }, r.Select(x => x.Title).OrderBy(x => x).ToArray());
    }

    [Fact]
    public void TagSetParsesAndFormats()
    {
        Assert.Equal(new[] { "a", "B" }, TagSet.Parse(" a, B; a ,, #B "));
        Assert.Equal("a, B", TagSet.Format(new[] { "a", "B", "A" }));
    }
}

public class SearchFilterTests
{
    private static PadList L(string title, bool archived = false, int? cat = null, params string[] items) => new()
    {
        Title = title,
        IsArchived = archived,
        CategoryId = cat,
        ModifiedAt = DateTime.UtcNow,
        Items = items.Select(t => new ListItem { Text = t }).ToList(),
    };

    [Fact]
    public void SearchReachesArchivedLists()
    {
        var lists = new[] { L("Active", items: "needle"), L("Old", archived: true, items: "needle") };
        var browsing = ListQuery.Filter(lists, new ListQuery.FilterOptions(Query: "needle")).ToList();
        Assert.Single(browsing); // plain filter pass excludes archived
        var searching = ListQuery.Filter(lists, new ListQuery.FilterOptions(Query: "needle", IncludeArchived: true)).ToList();
        Assert.Equal(2, searching.Count);
    }

    [Fact]
    public void FiltersCombineCategoryTagAndText()
    {
        var a = L("Alpha", cat: 1, items: "milk"); a.Tags = new List<string> { "home" };
        var b = L("Beta", cat: 2, items: "milk"); b.Tags = new List<string> { "home" };
        var c = L("Gamma", cat: 1, items: "eggs"); c.Tags = new List<string> { "home" };
        var r = ListQuery.Filter(new[] { a, b, c }, new ListQuery.FilterOptions(CategoryId: 1, Tag: "home", Query: "milk")).ToList();
        Assert.Equal("Alpha", Assert.Single(r).Title);
    }

    [Fact]
    public void ArchivedSmartFilterShowsArchivedOnly()
    {
        var lists = new[] { L("A"), L("B", archived: true) };
        var r = ListQuery.Filter(lists, new ListQuery.FilterOptions(Filter: SmartFilter.Archived)).ToList();
        Assert.Equal("B", Assert.Single(r).Title);
    }
}

public class BackupV2Tests : IDisposable
{
    private readonly TempDb _t = new();
    public void Dispose() => _t.Dispose();

    private async Task<string> MakeBackupAsync(string name = "backup.zip")
    {
        var l = await _t.Svc.SaveListAsync(new PadList { Title = "Keep Me", Tags = new List<string> { "safe" } });
        await _t.Svc.SaveItemAsync(new ListItem { ListId = l.Id, Text = "Precious", Tags = new List<string> { "safe" } });
        await new TemplateService(_t.Svc).SaveAsTemplateAsync((await _t.Svc.GetListWithItemsAsync(l.Id))!, "Keep Template");
        var zip = Path.Combine(_t.Dir, name);
        await new BackupService(_t.Svc).ExportAsync(zip, new AppSettings());
        return zip;
    }

    [Fact]
    public async Task RoundTripKeepsTagsAndTemplates()
    {
        var zip = await MakeBackupAsync();
        var other = new SqliteDataService(Path.Combine(_t.Dir, "other.db"));
        await other.InitializeAsync();
        await new BackupService(other).ImportAsync(zip);
        var lists = await other.GetListsAsync(true);
        var got = Assert.Single(lists);
        Assert.Equal("Keep Me", got.Title);
        Assert.Contains("safe", got.Tags);
        Assert.Contains("safe", Assert.Single(got.Items).Tags);
        Assert.Equal("Keep Template", Assert.Single(await other.GetTemplatesAsync()).Name);
    }

    [Fact]
    public async Task TamperedBackupIsRejectedAndDataStays()
    {
        var zip = await MakeBackupAsync();
        // Rewrite backup.json with changed content but the old checksum.
        string json;
        using (var archive = ZipFile.OpenRead(zip)) { using var r = new StreamReader(archive.GetEntry("backup.json")!.Open()); json = r.ReadToEnd(); }
        var doc = JsonSerializer.Deserialize<BackupSnapshot>(json, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase })!;
        doc.Lists[0].Title = "Tampered";
        var tampered = Path.Combine(_t.Dir, "tampered.zip");
        using (var stream = File.Create(tampered))
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create))
        {
            var entry = archive.CreateEntry("backup.json");
            using var w = new StreamWriter(entry.Open());
            w.Write(JsonSerializer.Serialize(doc, new JsonSerializerOptions { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase }));
        }
        var other = new SqliteDataService(Path.Combine(_t.Dir, "victim.db"));
        await other.InitializeAsync();
        var keep = await other.SaveListAsync(new PadList { Title = "Do Not Lose" });
        var ex = await Assert.ThrowsAsync<InvalidDataException>(() => new BackupService(other).ImportAsync(tampered));
        Assert.Contains("checksum", ex.Message, StringComparison.OrdinalIgnoreCase);
        Assert.NotNull(await other.GetListWithItemsAsync(keep.Id));
    }

    [Fact]
    public async Task FutureSchemaIsRejected()
    {
        var zip = await MakeBackupAsync();
        string json;
        using (var archive = ZipFile.OpenRead(zip)) { using var r = new StreamReader(archive.GetEntry("backup.json")!.Open()); json = r.ReadToEnd(); }
        json = json.Replace("\"schemaVersion\": 2", "\"schemaVersion\": 99");
        var future = Path.Combine(_t.Dir, "future.zip");
        using (var stream = File.Create(future))
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create))
        { var entry = archive.CreateEntry("backup.json"); using var w = new StreamWriter(entry.Open()); w.Write(json); }
        await Assert.ThrowsAsync<InvalidDataException>(() => new BackupService(_t.Svc).ImportAsync(future));
    }
}

public class TransferTests : IDisposable
{
    private readonly TempDb _t = new();
    public void Dispose() => _t.Dispose();
    private static PadList Sample() => new()
    {
        Title = "Groceries",
        Tags = new List<string> { "home" },
        Items = new List<ListItem>
        {
            new() { Text = "Milk, whole", IsChecked = true, SortOrder = 0, Priority = Priority.High, Tags = new List<string> { "dairy" } },
            new() { Text = "Eggs \"free range\"", SortOrder = 1 },
        },
    };

    [Fact]
    public async Task MarkdownRoundTrip()
    {
        var svc = new ListTransferService(_t.Svc);
        var path = Path.Combine(_t.Dir, "groceries.md");
        await svc.ExportListAsync(Sample(), path);
        var imported = await svc.ImportListAsync(path);
        Assert.Equal("Groceries", imported.Title);
        Assert.Contains("home", imported.Tags);
        Assert.Equal(2, imported.Items.Count);
        Assert.True(imported.Items[0].IsChecked);
        Assert.Equal("Milk, whole", imported.Items[0].Text);
    }

    [Fact]
    public async Task CsvRoundTripKeepsQuotedText()
    {
        var svc = new ListTransferService(_t.Svc);
        var path = Path.Combine(_t.Dir, "list.csv");
        await svc.ExportListAsync(Sample(), path);
        var imported = await svc.ImportListAsync(path);
        Assert.Equal("Eggs \"free range\"", imported.Items[1].Text);
        Assert.Equal(Priority.High, imported.Items[0].Priority);
        Assert.Contains("dairy", imported.Items[0].Tags);
    }

    [Fact]
    public void HtmlExportEscapesText()
    {
        var list = Sample();
        list.Items[0].Text = "<script>alert(1)</script>";
        var html = ListTransferService.RenderHtml(list);
        Assert.DoesNotContain("<script>", html);
        Assert.Contains("&lt;script&gt;", html);
        Assert.Contains("Groceries", html);
    }
}

public class TemplateTests : IDisposable
{
    private readonly TempDb _t = new();
    public void Dispose() => _t.Dispose();

    [Fact]
    public async Task SaveAndCreateFromTemplate()
    {
        var l = await _t.Svc.SaveListAsync(new PadList { Title = "Weekly", Tags = new List<string> { "routine" } });
        await _t.Svc.SaveItemAsync(new ListItem { ListId = l.Id, Text = "Review", IsChecked = true, Priority = Priority.High });
        var full = await _t.Svc.GetListWithItemsAsync(l.Id);
        var templates = new TemplateService(_t.Svc);
        var saved = await templates.SaveAsTemplateAsync(full!, "Weekly Template");
        Assert.True(saved.Id > 0);
        var created = await templates.CreateFromTemplateAsync(saved);
        Assert.NotEqual(l.Id, created.Id);
        Assert.Equal("Weekly", created.Title);
        var item = Assert.Single(created.Items);
        Assert.False(item.IsChecked); // template items start unchecked
        Assert.Equal(Priority.High, item.Priority);
        Assert.Contains("routine", created.Tags);
    }

    [Fact]
    public async Task TemplateCommandsNeedASelectedTemplate()
    {
        // v0.2.1 regression: the sidebar template buttons rendered live with
        // no template in existence. The commands now carry CanExecute guards
        // driven by the selection, like the v0.1.4 detail-pane guards.
        var vm = new MainViewModel(_t.Svc);
        await vm.LoadAsync();
        Assert.False(vm.CreateFromSelectedTemplateCommand.CanExecute(null));
        Assert.False(vm.DeleteSelectedTemplateCommand.CanExecute(null));
        var l = await _t.Svc.SaveListAsync(new PadList { Title = "Weekly" });
        var saved = await new TemplateService(_t.Svc).SaveAsTemplateAsync(l, "Weekly Template");
        vm.Templates.Add(saved);
        vm.SelectedTemplate = saved;
        Assert.True(vm.CreateFromSelectedTemplateCommand.CanExecute(null));
        Assert.True(vm.DeleteSelectedTemplateCommand.CanExecute(null));
        vm.SelectedTemplate = null;
        Assert.False(vm.CreateFromSelectedTemplateCommand.CanExecute(null));
        Assert.False(vm.DeleteSelectedTemplateCommand.CanExecute(null));
    }
}

public class AutoBackupTests : IDisposable
{
    private readonly TempDb _t = new();
    public void Dispose() => _t.Dispose();

    [Fact]
    public async Task RunsOncePerDayAndPrunesToBound()
    {
        var folder = Path.Combine(_t.Dir, "auto");
        var settings = new AppSettings { AutoBackupEnabled = true, AutoBackupFolder = folder };
        var svc = new AutoBackupService(_t.Svc);
        var day = new DateTime(2026, 12, 13, 8, 0, 0, DateTimeKind.Utc);
        Assert.NotNull(await svc.RunIfDueAsync(settings, day));
        Assert.Null(await svc.RunIfDueAsync(settings, day.AddHours(3))); // same day: not due
        Assert.NotNull(await svc.RunIfDueAsync(settings, day.AddDays(1)));
        // Seed old VERIFIED backups and prune (desk redesign Phase 4:
        // pruning only ever touches verified owned auto backups).
        var backup = new BackupService(_t.Svc);
        for (var i = 0; i < AutoBackupService.MaxHistory + 3; i++)
            await backup.ExportAsync(Path.Combine(folder, $"listpad-backup-202601{i + 1:00}.zip"), settings);
        // A corrupt file that merely matches the name pattern is not
        // ours to delete and does not count toward the kept history.
        var corrupt = Path.Combine(folder, "listpad-backup-20260105.zip.tmp-corrupt");
        File.WriteAllText(Path.Combine(folder, "listpad-backup-20260202.zip"), "x");
        File.WriteAllText(Path.Combine(folder, "manual-backup.zip"), "x");
        svc.Prune(folder);
        var kept = Directory.GetFiles(folder, "listpad-backup-*.zip");
        Assert.Equal(AutoBackupService.MaxHistory + 1, kept.Length); // 7 verified + the corrupt one, untouched
        Assert.True(File.Exists(Path.Combine(folder, "listpad-backup-20260202.zip")), "unverified files are never pruned");
        Assert.True(File.Exists(Path.Combine(folder, "manual-backup.zip")), "manual backups are never pruned");
    }

    [Fact]
    public void OffByDefaultAndNotDueWithoutFolder()
    {
        var s = new AppSettings();
        Assert.False(s.AutoBackupEnabled);
        Assert.False(AutoBackupService.IsDue(s, DateTime.UtcNow));
        s.AutoBackupEnabled = true;
        Assert.False(AutoBackupService.IsDue(s, DateTime.UtcNow));
    }
}

public class FormatterAndViewModelFeatureTests : IDisposable
{
    private readonly TempDb _t = new();
    public void Dispose() => _t.Dispose();

    [Fact]
    public void FormatterParsesHeadingBoldItalicUnderlineBullet()
    {
        var lines = TextFormatter.Format("# Title\n**bold** and *italic*\n++under++\n• point");
        Assert.Equal(1, lines[0].HeadingLevel);
        Assert.Contains(lines[1].Runs, r => r.Bold && r.Text == "bold");
        Assert.Contains(lines[1].Runs, r => r.Italic && r.Text == "italic");
        Assert.Contains(lines[2].Runs, r => r.Underline && r.Text == "under");
        Assert.True(lines[3].IsBullet);
    }

    [Fact]
    public async Task HideToggleAndExpandCollapseAtViewModelLevel()
    {
        var vm = new MainViewModel(_t.Svc);
        await vm.LoadAsync();
        await vm.NewListAsync();
        var list = vm.SelectedList!;
        await vm.HideSelectedAsync();
        Assert.True(list.IsHidden);
        Assert.DoesNotContain(vm.FilteredLists, x => x.Id == list.Id); // hidden excluded
        vm.ShowHidden = true;
        Assert.Contains(vm.FilteredLists, x => x.Id == list.Id);
        vm.CollapseAll();
        Assert.All(vm.FilteredLists, x => Assert.False(x.IsExpanded));
        vm.ExpandAll();
        Assert.All(vm.FilteredLists, x => Assert.True(x.IsExpanded));
        await vm.DeleteSelectedAsync();
    }

    [Fact]
    public async Task BackupRestoreRoundTripAtServiceLevel()
    {
        var l = await _t.Svc.SaveListAsync(new PadList { Title = "RoundTrip" });
        await _t.Svc.SaveItemAsync(new ListItem { ListId = l.Id, Text = "Item1" });
        var zip = Path.Combine(_t.Dir, "rt.zip");
        await new BackupService(_t.Svc).ExportAsync(zip);
        var other = new SqliteDataService(Path.Combine(_t.Dir, "other.db"));
        await other.InitializeAsync();
        await new BackupService(other).ImportAsync(zip);
        var got = Assert.Single(await other.GetListsAsync(true));
        Assert.Equal("RoundTrip", got.Title);
        Assert.Equal("Item1", Assert.Single(got.Items).Text);
    }

    [Fact]
    public async Task BadBackupRejectedBeforeDataChanges()
    {
        var keep = await _t.Svc.SaveListAsync(new PadList { Title = "Keep" });
        var zip = Path.Combine(_t.Dir, "bad.zip");
        using (var stream = File.Create(zip))
        using (var archive = new ZipArchive(stream, ZipArchiveMode.Create))
        { var entry = archive.CreateEntry("backup.json"); using var w = new StreamWriter(entry.Open()); w.Write("{\"app\":\"Other\"}"); }
        await Assert.ThrowsAsync<InvalidDataException>(() => new BackupService(_t.Svc).ImportAsync(zip));
        Assert.NotNull(await _t.Svc.GetListWithItemsAsync(keep.Id));
    }

    [Fact]
    public async Task MoveSelectedItemWithKeyboardDelta()
    {
        var l = await _t.Svc.SaveListAsync(new PadList { Title = "Keys" });
        await _t.Svc.SaveItemAsync(new ListItem { ListId = l.Id, Text = "A", SortOrder = 0 });
        await _t.Svc.SaveItemAsync(new ListItem { ListId = l.Id, Text = "B", SortOrder = 1 });
        var vm = new MainViewModel(_t.Svc);
        await vm.LoadAsync();
        vm.SelectedList = vm.Lists.First(x => x.Id == l.Id);
        var b = vm.SelectedList.Items.First(x => x.Text == "B");
        await vm.MoveSelectedItemAsync(b, -1); // Ctrl+Up
        Assert.Equal("B", vm.SelectedList.Items[0].Text);
        await vm.MoveSelectedItemAsync(b, 1); // Ctrl+Down
        Assert.Equal("B", vm.SelectedList.Items[1].Text);
    }

    [Fact]
    public async Task SearchInViewModelIncludesArchivedAndTagFilter()
    {
        var l = await _t.Svc.SaveListAsync(new PadList { Title = "ArchivedNeedle", IsArchived = true, Tags = new List<string> { "old" } });
        var vm = new MainViewModel(_t.Svc);
        await vm.LoadAsync();
        Assert.DoesNotContain(vm.FilteredLists, x => x.Id == l.Id);
        vm.SearchText = "needle";
        Assert.Contains(vm.FilteredLists, x => x.Id == l.Id); // search reaches archived
        vm.SearchText = "";
        vm.SelectedTag = "old";
        Assert.DoesNotContain(vm.FilteredLists, x => x.Id == l.Id); // archived still hidden in browse
        vm.IncludeArchived = true;
        Assert.Contains(vm.FilteredLists, x => x.Id == l.Id);
    }
}

public class StartupSmokeTests : IDisposable
{
    private readonly TempDb _t = new();
    public void Dispose() => _t.Dispose();

    /// <summary>Core-level staged startup on a clean profile: settings load,
    /// database init with migrations, first data load, first list create.
    /// The WPF launch itself stays Unverified on Linux (windows CI gate).</summary>
    [Fact]
    public async Task CleanProfileStartupSequence()
    {
        var settingsPath = Path.Combine(_t.Dir, "settings.json");
        var settings = AppSettings.Load(settingsPath); // missing file -> defaults
        Assert.Equal("CharcoalCrimson", settings.Theme);
        settings.Save(settingsPath);
        var svc = new SqliteDataService(Path.Combine(_t.Dir, "fresh.db"));
        await svc.InitializeAsync();
        var vm = new MainViewModel(svc);
        await vm.LoadAsync();
        Assert.Empty(vm.Lists);
        await vm.NewListAsync();
        Assert.NotNull(vm.SelectedList);
    }

    [Fact]
    public void SettingsNewFieldsRoundTrip()
    {
        var p = Path.Combine(_t.Dir, "s.json");
        new AppSettings { Theme = "HighContrast", AutoBackupEnabled = true, AutoBackupFolder = "C:\\Backups", AutoBackupLastUtc = new DateTime(2026, 12, 13, 0, 0, 0, DateTimeKind.Utc) }.Save(p);
        var s = AppSettings.Load(p);
        Assert.Equal("HighContrast", s.Theme);
        Assert.True(s.AutoBackupEnabled);
        Assert.Equal("C:\\Backups", s.AutoBackupFolder);
        Assert.NotNull(s.AutoBackupLastUtc);
    }
}

/// <summary>
/// XAML integrity checks from the WPF startup smoke gate: duplicate
/// resource keys fail only at runtime, theme dictionaries must carry the
/// same token keys, and no TwoWay binding may target a read-only ViewModel
/// property. Runs when the repo tree is reachable from the test binary
/// (local runs and CI checkouts); skips silently otherwise.
/// </summary>
public class XamlIntegrityTests
{
    private static string? RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "ListPad.sln"))) return dir.FullName;
            dir = dir.Parent;
        }
        return null;
    }

    [Fact]
    public void ThemeDictionariesShareTheSameKeysAndHaveNoDuplicates()
    {
        var root = RepoRoot();
        if (root == null) return;
        var themes = Directory.GetFiles(Path.Combine(root, "src", "ListPad", "Themes"), "*.xaml");
        Assert.True(themes.Length >= 3, "expected at least three theme dictionaries");
        List<string>? expected = null;
        foreach (var file in themes)
        {
            var keys = System.Text.RegularExpressions.Regex.Matches(File.ReadAllText(file), "x:Key=\"([^\"]+)\"")
                .Select(m => m.Groups[1].Value).ToList();
            Assert.Equal(keys.Count, keys.Distinct().Count()); // no duplicate keys in one dictionary
            if (expected == null) expected = keys.OrderBy(k => k).ToList();
            else Assert.Equal(expected, keys.OrderBy(k => k).ToList());
        }
    }

    [Fact]
    public void NoTwoWayBindingToReadOnlyViewModelProperties()
    {
        var root = RepoRoot();
        if (root == null) return;
        var readOnly = new[] { "HasSelectedList", "HasLists", "CanAddItem", "CanDeleteSelected", "PreviewText", "ItemCount", "CheckedCount", "ShowHiddenToolTip", "GridViewToolTip" };
        foreach (var file in Directory.GetFiles(Path.Combine(root, "src", "ListPad"), "*.xaml", SearchOption.AllDirectories))
        {
            var text = File.ReadAllText(file);
            foreach (var prop in readOnly)
                Assert.DoesNotContain($"{prop}, Mode=TwoWay", text);
        }
    }

    [Fact]
    public void AllXamlFilesParseAsXml()
    {
        var root = RepoRoot();
        if (root == null) return;
        foreach (var file in Directory.GetFiles(Path.Combine(root, "src", "ListPad"), "*.xaml", SearchOption.AllDirectories))
            System.Xml.Linq.XDocument.Load(file); // throws on malformed XML
    }

    [Fact]
    public void DialogsSizeToContentWithPinnedButtons()
    {
        // v0.2.1 regression: fixed dialog heights cut the action buttons off
        // (the New Category dialog showed no Create button at all). Every
        // dialog now sizes to its content and docks its buttons at the
        // bottom, with Enter/Esc wired through IsDefault/IsCancel.
        var root = RepoRoot();
        if (root == null) return;
        foreach (var name in new[] { "CategoryDialog.xaml", "SettingsDialog.xaml", "PromptDialog.xaml" })
        {
            var text = File.ReadAllText(Path.Combine(root, "src", "ListPad", "Views", name));
            Assert.Contains("SizeToContent=\"Height\"", text);
            Assert.DoesNotContain(" Height=\"", text); // no fixed window height
            Assert.Contains("DockPanel.Dock=\"Bottom\"", text);
            Assert.Contains("IsDefault=\"True\"", text);
            Assert.Contains("IsCancel=\"True\"", text);
        }
    }

    [Fact]
    public void CategoryCreateStaysDisabledUntilNameHasText()
    {
        var root = RepoRoot();
        if (root == null) return;
        var views = Path.Combine(root, "src", "ListPad", "Views");
        var xaml = File.ReadAllText(Path.Combine(views, "CategoryDialog.xaml"));
        Assert.Contains("x:Name=\"CreateButton\"", xaml);
        Assert.Contains("IsEnabled=\"False\"", xaml); // starts disabled
        var code = File.ReadAllText(Path.Combine(views, "CategoryDialog.xaml.cs"));
        Assert.Contains("CreateButton.IsEnabled", code);
        Assert.Contains("IsNullOrWhiteSpace(NameBox.Text)", code);
    }

    [Fact]
    public void ThemesPaintComboBoxFromThemeTokens()
    {
        // v0.2.1 regression: the ComboBox style set colours only, so the
        // default template painted the box and popup white and the theme
        // text vanished. Every theme must carry the full template and a
        // ComboBoxItem style.
        var root = RepoRoot();
        if (root == null) return;
        foreach (var file in Directory.GetFiles(Path.Combine(root, "src", "ListPad", "Themes"), "*.xaml"))
        {
            var text = File.ReadAllText(file);
            Assert.Contains("ThemedComboBoxTemplate", text);
            Assert.Contains("PART_Popup", text);
            Assert.Contains("TargetType=\"ComboBoxItem\"", text);
            Assert.Contains("SurfaceBrush", text);
        }
    }

    [Fact]
    public void SettingsFolderFieldFollowsTheBackupToggle()
    {
        var root = RepoRoot();
        if (root == null) return;
        var views = Path.Combine(root, "src", "ListPad", "Views");
        var xaml = File.ReadAllText(Path.Combine(views, "SettingsDialog.xaml"));
        Assert.Contains("x:Name=\"BrowseButton\"", xaml);
        var code = File.ReadAllText(Path.Combine(views, "SettingsDialog.xaml.cs"));
        Assert.Contains("FolderBox.IsEnabled", code);
        Assert.Contains("BrowseButton.IsEnabled", code);
    }
}

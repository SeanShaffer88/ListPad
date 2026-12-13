using System.IO.Compression;
using System.Text;
using ListPad.Core.Models;
using ListPad.Core.Services;
using Microsoft.Data.Sqlite;
using Xunit;
namespace ListPad.Tests;

/// <summary>Phase 0 (desk redesign): data safety. Frozen backup DTOs,
/// atomic restore, newer-schema refusal, consistent snapshots, staged
/// database import, and the Delete-key focus scope in the shell.</summary>
public class Phase0BackupFixtureTests
{
    private static string FixturePath(string name)
    {
        // Fixtures live next to the test sources; walk up from the test
        // assembly to the repo root, as the XAML integrity tests do.
        var dir = AppContext.BaseDirectory;
        while (dir != null && !File.Exists(Path.Combine(dir, "ListPad.sln"))) dir = Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);
        var path = Path.Combine(dir!, "tests", "ListPad.Tests", "Fixtures", name);
        Assert.True(File.Exists(path), "Missing fixture " + path);
        return path;
    }

    /// <summary>Wraps a fixture's exact backup.json bytes in a ZIP, the
    /// way the old app shipped it, in a fresh temp folder.</summary>
    private static string FixtureZip(TempDb t, string jsonName)
    {
        var zipPath = Path.Combine(t.Dir, jsonName + ".zip");
        using var fs = File.Create(zipPath);
        using var zip = new ZipArchive(fs, ZipArchiveMode.Create);
        var entry = zip.CreateEntry("backup.json");
        using var entryStream = entry.Open();
        var bytes = File.ReadAllBytes(FixturePath(jsonName));
        entryStream.Write(bytes, 0, bytes.Length);
        return zipPath;
    }

    /// <summary>The same genuine v2 content carrying the checksum the
    /// Windows app wrote. v0.2.x hashed the indented JSON as emitted,
    /// and the indented writer uses Environment.NewLine, so a backup
    /// written on Windows carries the CRLF-newline hash while the
    /// committed fixture (generated on Linux) carries the LF one.
    /// Both must verify; this is the Windows CI failure mode.</summary>
    [Fact]
    public async Task GenuineV2FixtureWithWindowsChecksumVerifiesAndRestores()
    {
        const string lfChecksum = "F4BA7F96FEB4CB5AD8B2B6F2D53DD11432A4298B94239321340868CEFCF8A776";
        const string crlfChecksum = "EBBE05DCF9E82F5770FA12D738B77C9C8A605253EFE7456572510E4E4E6B6D1A";
        using var t = new TempDb();
        var json = File.ReadAllText(FixturePath("backup-v2.json"));
        Assert.Contains(lfChecksum, json);
        var zipPath = Path.Combine(t.Dir, "backup-v2-windows.zip");
        using (var fs = File.Create(zipPath))
        using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
        {
            var entry = zip.CreateEntry("backup.json");
            using var entryStream = entry.Open();
            var bytes = Encoding.UTF8.GetBytes(json.Replace(lfChecksum, crlfChecksum));
            entryStream.Write(bytes, 0, bytes.Length);
        }
        var backup = new BackupService(t.Svc);
        await backup.ImportAsync(zipPath);
        var lists = await t.Svc.GetListsAsync(true);
        Assert.Single(lists);
    }

    [Fact]
    public async Task GenuineV2FixtureVerifiesAndRestores()
    {
        using var t = new TempDb();
        var backup = new BackupService(t.Svc);
        var settings = await backup.ImportAsync(FixtureZip(t, "backup-v2.json"));
        var lists = await t.Svc.GetListsAsync(true);
        var packing = Assert.Single(lists);
        Assert.Equal("Packing", packing.Title);
        Assert.True(packing.IsPinned);
        Assert.Equal(new[] { "travel" }, packing.Tags);
        Assert.Equal(2, packing.Items.Count);
        Assert.Contains(packing.Items, i => i.Text == "passport" && i.IsChecked);
        Assert.Contains(packing.Items, i => i.Text == "charge phone" && i.DueDate == new DateTime(2026, 1, 5));
        Assert.Single(await t.Svc.GetCategoriesAsync());
        Assert.Single(await t.Svc.GetTemplatesAsync());
        Assert.NotNull(settings);
        Assert.Equal("Light", settings!.Theme);
    }

    [Fact]
    public async Task GenuineV1FixtureRestoresAsLegacy()
    {
        using var t = new TempDb();
        var backup = new BackupService(t.Svc);
        await backup.ImportAsync(FixtureZip(t, "backup-v1.json"));
        var lists = await t.Svc.GetListsAsync(true);
        var packing = Assert.Single(lists);
        Assert.Equal("Packing", packing.Title);
        Assert.Equal(2, packing.Items.Count);
        Assert.Empty(await t.Svc.GetTemplatesAsync()); // v1 had no templates.
    }

    [Fact]
    public async Task TamperedV2FixtureIsRefusedByChecksum()
    {
        using var t = new TempDb();
        var dir = Path.Combine(t.Dir, "tamper");
        Directory.CreateDirectory(dir);
        var target = Path.Combine(dir, "tampered.zip");
        // Rewrite the genuine fixture with one title changed; the frozen
        // checksum must catch it before anything is restored.
        using (var src = ZipFile.OpenRead(FixtureZip(t, "backup-v2.json")))
        using (var dst = ZipFile.Open(target, ZipArchiveMode.Create))
        {
            foreach (var e in src.Entries)
            {
                var copy = dst.CreateEntry(e.Name);
                await using var input = e.Open();
                await using var output = copy.Open();
                using var reader = new StreamReader(input);
                var text = (await reader.ReadToEndAsync()).Replace("Packing", "Hacking");
                var bytes = Encoding.UTF8.GetBytes(text);
                await output.WriteAsync(bytes);
            }
        }
        var backup = new BackupService(t.Svc);
        await Assert.ThrowsAsync<InvalidDataException>(() => backup.ImportAsync(target));
        Assert.Empty(await t.Svc.GetListsAsync(true));
    }

    [Fact]
    public async Task DuplicateBackupEntryIsRefused()
    {
        using var t = new TempDb();
        var target = Path.Combine(t.Dir, "dup.zip");
        using (var fs = File.Create(target))
        using (var zip = new ZipArchive(fs, ZipArchiveMode.Create))
        {
            foreach (var _ in Enumerable.Range(0, 2))
            {
                var e = zip.CreateEntry("backup.json");
                await using var s = e.Open();
                await s.WriteAsync(Encoding.UTF8.GetBytes("{\"app\":\"ListPad\",\"schemaVersion\":1,\"categories\":[],\"lists\":[]}"));
            }
        }
        var backup = new BackupService(t.Svc);
        await Assert.ThrowsAsync<InvalidDataException>(() => backup.ImportAsync(target));
    }
}

public class Phase0AtomicRestoreTests
{
    [Fact]
    public async Task MidRestoreFailureRollsBackEverything()
    {
        using var t = new TempDb();
        var keep = await t.Svc.SaveListAsync(new PadList { Title = "Keep me" });
        await t.Svc.SaveItemAsync(new ListItem { ListId = keep.Id, Text = "still here" });
        // A trigger that aborts the restore halfway: the second list's
        // item insert fails inside the replace transaction.
        await using (var c = new SqliteConnection($"Data Source={t.DbPath}"))
        {
            c.Open();
            using var cmd = c.CreateCommand();
            cmd.CommandText = "CREATE TRIGGER fail_boom BEFORE INSERT ON ListItems WHEN NEW.Text='BOOM' BEGIN SELECT RAISE(ABORT, 'forced failure'); END;";
            cmd.ExecuteNonQuery();
        }
        var snapshot = new BackupSnapshot
        {
            Categories = new List<Category>(),
            Lists = new List<PadList>
            {
                new() { Title = "First", Items = new List<ListItem> { new() { Text = "fine", SortOrder = 0 } } },
                new() { Title = "Second", Items = new List<ListItem> { new() { Text = "BOOM", SortOrder = 0 } } },
            },
            Templates = new List<ListTemplate>(),
        };
        await Assert.ThrowsAnyAsync<Exception>(() => t.Svc.ReplaceAllAsync(snapshot));
        var lists = await t.Svc.GetListsAsync(true);
        var only = Assert.Single(lists);
        Assert.Equal("Keep me", only.Title);
        Assert.Single(only.Items);
    }

    [Fact]
    public async Task RestorePreservesTimestampsExactly()
    {
        using var t = new TempDb();
        var created = new DateTime(2025, 5, 6, 7, 8, 9, DateTimeKind.Utc);
        var modified = new DateTime(2025, 6, 7, 8, 9, 10, DateTimeKind.Utc);
        var snapshot = new BackupSnapshot
        {
            Lists = new List<PadList>
            {
                new() { Title = "Dated", CreatedAt = created, ModifiedAt = modified,
                    Items = new List<ListItem> { new() { Text = "x", SortOrder = 0 } } },
            },
        };
        await t.Svc.ReplaceAllAsync(snapshot);
        var got = Assert.Single(await t.Svc.GetListsAsync(true));
        Assert.Equal(created, got.CreatedAt);
        Assert.Equal(modified, got.ModifiedAt);
    }

    [Fact]
    public async Task ItemWritesTouchParentModifiedAt()
    {
        using var t = new TempDb();
        var list = await t.Svc.SaveListAsync(new PadList { Title = "Touched" });
        var before = (await t.Svc.GetListWithItemsAsync(list.Id))!.ModifiedAt;
        await Task.Delay(15);
        var item = await t.Svc.SaveItemAsync(new ListItem { ListId = list.Id, Text = "edit" });
        var afterAdd = (await t.Svc.GetListWithItemsAsync(list.Id))!.ModifiedAt;
        Assert.True(afterAdd > before, "Item add must touch the parent ModifiedAt.");
        await Task.Delay(15);
        await t.Svc.DeleteItemAsync(item.Id);
        var afterDelete = (await t.Svc.GetListWithItemsAsync(list.Id))!.ModifiedAt;
        Assert.True(afterDelete > afterAdd, "Item delete must touch the parent ModifiedAt.");
    }
}

public class Phase0SchemaGuardTests
{
    [Fact]
    public async Task NewerDatabaseSchemaIsRefusedBeforeWrites()
    {
        using var t = new TempDb();
        await t.Svc.SaveListAsync(new PadList { Title = "Precious" });
        await using (var c = new SqliteConnection($"Data Source={t.DbPath}"))
        {
            c.Open();
            using var cmd = c.CreateCommand();
            cmd.CommandText = "PRAGMA user_version=99;";
            cmd.ExecuteNonQuery();
        }
        var svc = new SqliteDataService(t.DbPath);
        await Assert.ThrowsAsync<InvalidDataException>(() => svc.InitializeAsync());
        // The data is still there, readable by hand, untouched.
        await using var c2 = new SqliteConnection($"Data Source={t.DbPath}");
        c2.Open();
        using var q = c2.CreateCommand();
        q.CommandText = "SELECT COUNT(*) FROM Lists;";
        Assert.Equal(1, Convert.ToInt32(q.ExecuteScalar()));
    }

    [Fact]
    public async Task PreMigrationSafetyCopyIsAConsistentSnapshot()
    {
        using var t = new TempDb();
        // Build a v1 database by hand (base shape only), then migrate.
        var legacy = Path.Combine(t.Dir, "legacy.db");
        await using (var c = new SqliteConnection($"Data Source={legacy}"))
        {
            c.Open();
            using var cmd = c.CreateCommand();
            cmd.CommandText = @"
CREATE TABLE Categories(Id INTEGER PRIMARY KEY AUTOINCREMENT, Name TEXT NOT NULL, ColorHex TEXT NOT NULL DEFAULT '#DC2645');
CREATE TABLE Lists(Id INTEGER PRIMARY KEY AUTOINCREMENT, Title TEXT NOT NULL, Description TEXT, CategoryId INTEGER, IsPinned INTEGER NOT NULL DEFAULT 0, IsArchived INTEGER NOT NULL DEFAULT 0, CreatedAt TEXT NOT NULL, ModifiedAt TEXT NOT NULL);
CREATE TABLE ListItems(Id INTEGER PRIMARY KEY AUTOINCREMENT, ListId INTEGER NOT NULL, Text TEXT NOT NULL, IsChecked INTEGER NOT NULL DEFAULT 0, SortOrder INTEGER NOT NULL DEFAULT 0, DueDate TEXT, Priority INTEGER NOT NULL DEFAULT 1);
INSERT INTO Lists(Title, CreatedAt, ModifiedAt) VALUES('Snapshot List', '2026-01-01T00:00:00.0000000Z', '2026-01-01T00:00:00.0000000Z');
PRAGMA user_version=1;";
            cmd.ExecuteNonQuery();
        }
        var svc = new SqliteDataService(legacy);
        await svc.InitializeAsync();
        var bak = legacy + ".pre-migration-v1.bak";
        Assert.True(File.Exists(bak), "The pre-migration safety copy is missing.");
        await using var bc = new SqliteConnection($"Data Source={bak}");
        bc.Open();
        using var bq = bc.CreateCommand();
        bq.CommandText = "SELECT Title FROM Lists;";
        Assert.Equal("Snapshot List", Convert.ToString(bq.ExecuteScalar()));
    }

    [Fact]
    public async Task ForeignDatabaseFileIsRefusedOnImport()
    {
        using var t = new TempDb();
        var foreign = Path.Combine(t.Dir, "foreign.db");
        await using (var c = new SqliteConnection($"Data Source={foreign}"))
        {
            c.Open();
            using var cmd = c.CreateCommand();
            cmd.CommandText = "CREATE TABLE SomethingElse(Id INTEGER);";
            cmd.ExecuteNonQuery();
        }
        await Assert.ThrowsAsync<InvalidDataException>(() => t.Svc.ImportAsync(foreign));
        Assert.Empty(await t.Svc.GetListsAsync(true));
    }

    [Fact]
    public async Task ExportImportRoundTripThroughSnapshot()
    {
        using var t = new TempDb();
        var list = await t.Svc.SaveListAsync(new PadList { Title = "Round trip" });
        await t.Svc.SaveItemAsync(new ListItem { ListId = list.Id, Text = "carry me" });
        var exported = Path.Combine(t.Dir, "export.db");
        await t.Svc.ExportAsync(exported);
        using var other = new TempDb();
        await other.Svc.ImportAsync(exported);
        var got = Assert.Single(await other.Svc.GetListsAsync(true));
        Assert.Equal("Round trip", got.Title);
        Assert.Single(got.Items);
    }
}

public class Phase0ShellIntegrityTests
{
    private static string RepoRoot()
    {
        var dir = AppContext.BaseDirectory;
        while (dir != null && !File.Exists(Path.Combine(dir, "ListPad.sln"))) dir = Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);
        return dir!;
    }

    [Fact]
    public void DeleteKeyIsFocusScopedAndNotWindowGlobal()
    {
        var root = RepoRoot();
        var xaml = File.ReadAllText(Path.Combine(root, "src", "ListPad", "Views", "MainWindow.xaml"));
        Assert.DoesNotContain("Key=\"Delete\" Command=", xaml);
        var code = File.ReadAllText(Path.Combine(root, "src", "ListPad", "Views", "MainWindow.xaml.cs"));
        Assert.Contains("FocusIsInCardShelf", code);
        Assert.Contains("TextBox", code);
        Assert.Contains("ComboBox", code);
    }

    [Fact]
    public void SelectionSubscriptionIsDetachedOnChange()
    {
        var root = RepoRoot();
        var code = File.ReadAllText(Path.Combine(root, "src", "ListPad", "Views", "MainWindow.xaml.cs"));
        Assert.Contains("_watchedList.PropertyChanged -= OnWatchedListChanged", code);
        Assert.Contains("WatchSelectedList(Vm.SelectedList)", code);
    }
}

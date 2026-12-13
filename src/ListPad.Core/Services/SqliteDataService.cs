
using System.Text.Json;
using ListPad.Core.Models;
using Microsoft.Data.Sqlite;
namespace ListPad.Core.Services;

/// <summary>
/// SQLite data service. Data-safety rules (Phase 0 of the desk redesign):
/// - Every multi-write mutation runs on ONE connection inside ONE
///   transaction (<see cref="WriteAtomicallyAsync{T}"/>). A failure rolls
///   the whole mutation back; callers refresh the view only from committed
///   data.
/// - Item writes touch the parent list's ModifiedAt in the same
///   transaction, so "Edited today" sees real item edits.
/// - A database whose schema version is newer than this build is refused
///   before any write, never silently downgraded.
/// - The pre-migration safety copy is a consistent SQLite snapshot
///   (VACUUM INTO), so WAL content is never lost by a raw file copy.
/// - Raw database import is staged and validated before it can replace
///   the live file; export is a consistent snapshot, never a file copy of
///   a live WAL database.
/// </summary>
public class SqliteDataService : IDataService
{
    private readonly string _dbPath;
    private readonly IReadOnlyList<MigrationStep> _migrations;
    private readonly TimeProvider _clock;
    public string DbPath => _dbPath;
    public SqliteDataService(string dbPath) : this(dbPath, SchemaMigrations.All) { }
    /// <summary>Test seam: a custom step list lets tests prove that a failed
    /// migration leaves the database untouched.</summary>
    public SqliteDataService(string dbPath, IReadOnlyList<MigrationStep> migrations, TimeProvider? clock = null) { _dbPath = dbPath; _migrations = migrations; _clock = clock ?? TimeProvider.System; }

    private int MaxKnownVersion => Math.Max(1, _migrations.Count == 0 ? 1 : _migrations.Max(m => m.Version));

    private SqliteConnection Open()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_dbPath)!);
        var c = new SqliteConnection($"Data Source={_dbPath}");
        c.Open();
        using var cmd = c.CreateCommand(); cmd.CommandText = "PRAGMA foreign_keys=ON;"; cmd.ExecuteNonQuery();
        return c;
    }

    public async Task InitializeAsync()
    {
        await using var c = Open();
        var version = await GetUserVersionAsync(c);
        // Refuse a newer schema before any write: an old build must never
        // run its CREATE/migration path against a database it cannot read.
        if (version > MaxKnownVersion)
            throw new InvalidDataException(
                $"This database uses schema version {version}, but this ListPad only understands up to {MaxKnownVersion}. " +
                "Update ListPad before opening this database. Nothing was changed.");
        await using var cmd = c.CreateCommand();
        // Base schema (the v1 shape). Schema upgrades are explicit migration
        // steps below, driven by PRAGMA user_version — never edit the base
        // CREATE statements to add a column; add a migration step instead.
        cmd.CommandText = @"
CREATE TABLE IF NOT EXISTS Categories(Id INTEGER PRIMARY KEY AUTOINCREMENT, Name TEXT NOT NULL, ColorHex TEXT NOT NULL DEFAULT '#DC2645');
CREATE TABLE IF NOT EXISTS Lists(Id INTEGER PRIMARY KEY AUTOINCREMENT, Title TEXT NOT NULL, Description TEXT, CategoryId INTEGER REFERENCES Categories(Id) ON DELETE SET NULL, IsPinned INTEGER NOT NULL DEFAULT 0, IsArchived INTEGER NOT NULL DEFAULT 0, CreatedAt TEXT NOT NULL, ModifiedAt TEXT NOT NULL);
CREATE TABLE IF NOT EXISTS ListItems(Id INTEGER PRIMARY KEY AUTOINCREMENT, ListId INTEGER NOT NULL REFERENCES Lists(Id) ON DELETE CASCADE, Text TEXT NOT NULL, IsChecked INTEGER NOT NULL DEFAULT 0, SortOrder INTEGER NOT NULL DEFAULT 0, DueDate TEXT, Priority INTEGER NOT NULL DEFAULT 1);
CREATE INDEX IF NOT EXISTS IX_Lists_CategoryId ON Lists(CategoryId);
CREATE INDEX IF NOT EXISTS IX_ListItems_ListId ON ListItems(ListId);";
        await cmd.ExecuteNonQueryAsync();
        if (version < 1) { await SetUserVersionAsync(c, 1); version = 1; }
        // Ordered migration framework: run each pending step in its own
        // transaction, together with the user_version bump. A failed step
        // rolls back, so the database stays at the last good version.
        var pending = _migrations.Where(m => m.Version > version).OrderBy(m => m.Version).ToList();
        if (pending.Count > 0)
        {
            WritePreMigrationBackup(version);
            foreach (var step in pending)
            {
                await using var tx = await c.BeginTransactionAsync();
                try
                {
                    await step.Apply(c);
                    await SetUserVersionAsync(c, step.Version);
                    await tx.CommitAsync();
                }
                catch
                {
                    await tx.RollbackAsync();
                    throw;
                }
            }
        }
    }

    /// <summary>One safety copy of the database, written before migrations
    /// run on an existing database. It is a consistent SQLite snapshot
    /// (VACUUM INTO on a separate connection), so committed WAL content is
    /// included — a raw file copy could silently drop it. Kept next to the
    /// database; never overwritten once written for a given source
    /// version.</summary>
    private void WritePreMigrationBackup(int fromVersion)
    {
        try
        {
            if (!File.Exists(_dbPath) || new FileInfo(_dbPath).Length == 0) return;
            var backup = _dbPath + $".pre-migration-v{fromVersion}.bak";
            if (File.Exists(backup)) return;
            using var c = new SqliteConnection($"Data Source={_dbPath}");
            c.Open();
            using var cmd = c.CreateCommand();
            cmd.CommandText = "VACUUM INTO $path;";
            cmd.Parameters.AddWithValue("$path", backup);
            cmd.ExecuteNonQuery();
        }
        catch { /* The backup is a safety net, not a gate: migration still runs. */ }
    }

    private static async Task<int> GetUserVersionAsync(SqliteConnection c)
    {
        await using var cmd = c.CreateCommand(); cmd.CommandText = "PRAGMA user_version;";
        return Convert.ToInt32(await cmd.ExecuteScalarAsync());
    }
    private static async Task SetUserVersionAsync(SqliteConnection c, int version)
    {
        await using var cmd = c.CreateCommand(); cmd.CommandText = $"PRAGMA user_version={version};";
        await cmd.ExecuteNonQueryAsync();
    }
    private static string F(DateTime d) => d.ToString("o");
    private static DateTime P(string s) => DateTime.Parse(s, null, System.Globalization.DateTimeStyles.RoundtripKind);

    // ---- Atomic write infrastructure -------------------------------------
    // Every child helper inside the callback MUST use the connection and
    // transaction it is handed. Calling a public CRUD method from inside
    // would open a second connection and break the atomic guarantee.

    internal async Task<T> WriteAtomicallyAsync<T>(
        Func<SqliteConnection, SqliteTransaction, CancellationToken, Task<T>> apply,
        CancellationToken ct = default)
    {
        await InitializeAsync();
        ct.ThrowIfCancellationRequested();
        await using var connection = Open();
        await using var tx = connection.BeginTransaction(deferred: false);
        var result = await apply(connection, tx, ct);
        ct.ThrowIfCancellationRequested();
        await tx.CommitAsync(CancellationToken.None);
        return result; // An exception before commit disposes/rolls back the transaction.
    }

    internal Task WriteAtomicallyAsync(
        Func<SqliteConnection, SqliteTransaction, CancellationToken, Task> apply,
        CancellationToken ct = default) =>
        WriteAtomicallyAsync<object?>(async (c, t, token) => { await apply(c, t, token); return null; }, ct);

    private static SqliteCommand Cmd(SqliteConnection c, SqliteTransaction tx, string sql)
    {
        var cmd = c.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = sql;
        return cmd;
    }

    private static async Task TouchListAsync(SqliteConnection c, SqliteTransaction tx, int listId, DateTime whenUtc)
    {
        await using var cmd = Cmd(c, tx, "UPDATE Lists SET ModifiedAt=$m WHERE Id=$id;");
        cmd.Parameters.AddWithValue("$m", F(whenUtc));
        cmd.Parameters.AddWithValue("$id", listId);
        await cmd.ExecuteNonQueryAsync();
    }

    private static async Task ReplaceTagsAsync(SqliteConnection c, SqliteTransaction tx, string table, string keyColumn, int keyId, IEnumerable<string>? tags)
    {
        await using var del = Cmd(c, tx, $"DELETE FROM {table} WHERE {keyColumn}=$id");
        del.Parameters.AddWithValue("$id", keyId);
        await del.ExecuteNonQueryAsync();
        foreach (var tag in TagSet.Normalize(tags))
        {
            await using var ins = Cmd(c, tx, $"INSERT INTO {table}({keyColumn}, Tag) VALUES($id, $tag)");
            ins.Parameters.AddWithValue("$id", keyId);
            ins.Parameters.AddWithValue("$tag", tag);
            await ins.ExecuteNonQueryAsync();
        }
    }

    private static async Task<int> InsertListRowAsync(SqliteConnection c, SqliteTransaction tx, PadList list)
    {
        await using var cmd = Cmd(c, tx, "INSERT INTO Lists(Title,Description,CategoryId,IsPinned,IsArchived,IsHidden,IsInbox,CreatedAt,ModifiedAt) VALUES($t,$d,$cat,$p,$a,$h,$ib,$c,$m); SELECT last_insert_rowid();");
        cmd.Parameters.AddWithValue("$t", list.Title);
        cmd.Parameters.AddWithValue("$d", (object?)list.Description ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$cat", (object?)list.CategoryId ?? DBNull.Value);
        cmd.Parameters.AddWithValue("$p", list.IsPinned ? 1 : 0);
        cmd.Parameters.AddWithValue("$a", list.IsArchived ? 1 : 0);
        cmd.Parameters.AddWithValue("$h", list.IsHidden ? 1 : 0);
        cmd.Parameters.AddWithValue("$ib", list.IsInbox ? 1 : 0);
        cmd.Parameters.AddWithValue("$c", F(list.CreatedAt));
        cmd.Parameters.AddWithValue("$m", F(list.ModifiedAt));
        return Convert.ToInt32(await cmd.ExecuteScalarAsync());
    }

    private static async Task<int> InsertItemRowAsync(SqliteConnection c, SqliteTransaction tx, ListItem item)
    {
        await using var cmd = Cmd(c, tx, "INSERT INTO ListItems(ListId,Text,IsChecked,SortOrder,DueDate,Priority,LinkedListId) VALUES($l,$t,$ch,$s,$d,$p,$ll); SELECT last_insert_rowid();");
        cmd.Parameters.AddWithValue("$l", item.ListId);
        cmd.Parameters.AddWithValue("$t", item.Text);
        cmd.Parameters.AddWithValue("$ch", item.IsChecked ? 1 : 0);
        cmd.Parameters.AddWithValue("$s", item.SortOrder);
        cmd.Parameters.AddWithValue("$d", item.DueDate.HasValue ? (object)F(item.DueDate.Value) : DBNull.Value);
        cmd.Parameters.AddWithValue("$p", (int)item.Priority);
        cmd.Parameters.AddWithValue("$ll", (object?)item.LinkedListId ?? DBNull.Value);
        return Convert.ToInt32(await cmd.ExecuteScalarAsync());
    }

    // ---- Reads ------------------------------------------------------------

    public async Task<IReadOnlyList<PadList>> GetListsAsync(bool includeArchived = false)
    {
        await InitializeAsync();
        var result = new List<PadList>();
        await using var c = Open(); await using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT Id,Title,Description,CategoryId,IsPinned,IsArchived,CreatedAt,ModifiedAt,IsHidden,IsInbox FROM Lists" + (includeArchived ? "" : " WHERE IsArchived=0");
        await using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync()) result.Add(new PadList { Id = r.GetInt32(0), Title = r.GetString(1), Description = r.IsDBNull(2) ? null : r.GetString(2), CategoryId = r.IsDBNull(3) ? null : r.GetInt32(3), IsPinned = r.GetInt32(4) == 1, IsArchived = r.GetInt32(5) == 1, CreatedAt = P(r.GetString(6)), ModifiedAt = P(r.GetString(7)), IsHidden = r.GetInt32(8) == 1, IsInbox = r.GetInt32(9) == 1 });
        foreach (var l in result) l.Items = (await GetItemsAsync(l.Id)).ToList();
        await AttachTagsAsync(result);
        return ListQuery.Sort(result).ToList();
    }

    /// <summary>Loads list and item tags (schema v3 tables) onto already
    /// loaded lists. Tag tables are small by design, so tags load in two
    /// queries and join in memory.</summary>
    private async Task AttachTagsAsync(List<PadList> lists)
    {
        if (lists.Count == 0) return;
        var listIds = lists.Select(l => l.Id).ToHashSet();
        var itemIds = lists.SelectMany(l => l.Items).Select(i => i.Id).ToHashSet();
        await using var c = Open();
        await using (var cmd = c.CreateCommand())
        {
            cmd.CommandText = "SELECT ListId, Tag FROM ListTags ORDER BY Tag";
            await using var r = await cmd.ExecuteReaderAsync();
            while (await r.ReadAsync())
            {
                var id = r.GetInt32(0);
                if (!listIds.Contains(id)) continue;
                lists.First(l => l.Id == id).Tags.Add(r.GetString(1));
            }
        }
        if (itemIds.Count == 0) return;
        await using var cmd2 = c.CreateCommand();
        cmd2.CommandText = "SELECT ItemId, Tag FROM ItemTags ORDER BY Tag";
        await using var r2 = await cmd2.ExecuteReaderAsync();
        while (await r2.ReadAsync())
        {
            var id = r2.GetInt32(0);
            if (!itemIds.Contains(id)) continue;
            lists.SelectMany(l => l.Items).First(i => i.Id == id).Tags.Add(r2.GetString(1));
        }
    }

    public async Task<PadList?> GetListWithItemsAsync(int id) { var all = await GetListsAsync(true); return all.FirstOrDefault(x => x.Id == id); }

    public async Task<IReadOnlyList<ListItem>> GetItemsAsync(int listId)
    {
        await InitializeAsync(); var result = new List<ListItem>(); await using var c = Open(); await using var cmd = c.CreateCommand(); cmd.CommandText = "SELECT Id,ListId,Text,IsChecked,SortOrder,DueDate,Priority,LinkedListId FROM ListItems WHERE ListId=$id ORDER BY SortOrder"; cmd.Parameters.AddWithValue("$id", listId);
        await using var r = await cmd.ExecuteReaderAsync(); while (await r.ReadAsync()) result.Add(new ListItem { Id = r.GetInt32(0), ListId = r.GetInt32(1), Text = r.GetString(2), IsChecked = r.GetInt32(3) == 1, SortOrder = r.GetInt32(4), DueDate = r.IsDBNull(5) ? null : P(r.GetString(5)), Priority = (Priority)r.GetInt32(6), LinkedListId = r.IsDBNull(7) ? null : r.GetInt32(7) }); return result;
    }

    // ---- Writes (all multi-write paths are atomic) ------------------------

    public async Task<PadList> SaveListAsync(PadList list)
    {
        list.Title = ListQuery.NormalizeTitle(list.Title);
        list.ModifiedAt = _clock.GetUtcNow().UtcDateTime;
        list.Tags = TagSet.Normalize(list.Tags);
        await WriteAtomicallyAsync(async (c, tx, ct) =>
        {
            if (list.Id == 0)
            {
                list.Id = await InsertListRowAsync(c, tx, list);
            }
            else
            {
                await using var cmd = Cmd(c, tx, "UPDATE Lists SET Title=$t,Description=$d,CategoryId=$cat,IsPinned=$p,IsArchived=$a,IsHidden=$h,IsInbox=$ib,ModifiedAt=$m WHERE Id=$id;");
                cmd.Parameters.AddWithValue("$id", list.Id);
                cmd.Parameters.AddWithValue("$t", list.Title); cmd.Parameters.AddWithValue("$d", (object?)list.Description ?? DBNull.Value); cmd.Parameters.AddWithValue("$cat", (object?)list.CategoryId ?? DBNull.Value); cmd.Parameters.AddWithValue("$p", list.IsPinned ? 1 : 0); cmd.Parameters.AddWithValue("$a", list.IsArchived ? 1 : 0); cmd.Parameters.AddWithValue("$h", list.IsHidden ? 1 : 0); cmd.Parameters.AddWithValue("$ib", list.IsInbox ? 1 : 0); cmd.Parameters.AddWithValue("$m", F(list.ModifiedAt));
                await cmd.ExecuteNonQueryAsync();
            }
            await ReplaceTagsAsync(c, tx, "ListTags", "ListId", list.Id, list.Tags);
        });
        return list;
    }

    public async Task DeleteListAsync(int id) => await WriteAtomicallyAsync(async (c, tx, ct) =>
    {
        // Deleting a target removes the reference, never the source
        // item: clear inbound links in the same transaction (the FK's
        // ON DELETE SET NULL covers pragma-enabled readers too).
        await using (var clear = Cmd(c, tx, "UPDATE ListItems SET LinkedListId=NULL WHERE LinkedListId=$id;"))
        { clear.Parameters.AddWithValue("$id", id); await clear.ExecuteNonQueryAsync(); }
        await using var cmd = Cmd(c, tx, "DELETE FROM ListItems WHERE ListId=$id; DELETE FROM Lists WHERE Id=$id;");
        cmd.Parameters.AddWithValue("$id", id);
        await cmd.ExecuteNonQueryAsync();
    });

    public async Task ArchiveListAsync(int id, bool archived = true) { var l = await GetListWithItemsAsync(id); if (l == null) return; l.IsArchived = archived; await SaveListAsync(l); }
    public async Task HideListAsync(int id, bool hidden = true) { var l = await GetListWithItemsAsync(id); if (l == null) return; l.IsHidden = hidden; await SaveListAsync(l); }

    public async Task<ListItem> SaveItemAsync(ListItem item)
    {
        if (string.IsNullOrWhiteSpace(item.Text)) throw new ArgumentException("Item text must not be empty.");
        item.Text = item.Text.Trim();
        item.Tags = TagSet.Normalize(item.Tags);
        var now = _clock.GetUtcNow().UtcDateTime;
        await WriteAtomicallyAsync(async (c, tx, ct) =>
        {
            if (item.Id == 0)
            {
                item.Id = await InsertItemRowAsync(c, tx, item);
            }
            else
            {
                await using var cmd = Cmd(c, tx, "UPDATE ListItems SET Text=$t,IsChecked=$ch,SortOrder=$s,DueDate=$d,Priority=$p,LinkedListId=$ll WHERE Id=$id;");
                cmd.Parameters.AddWithValue("$id", item.Id);
                cmd.Parameters.AddWithValue("$t", item.Text); cmd.Parameters.AddWithValue("$ch", item.IsChecked ? 1 : 0); cmd.Parameters.AddWithValue("$s", item.SortOrder); cmd.Parameters.AddWithValue("$d", item.DueDate.HasValue ? (object)F(item.DueDate.Value) : DBNull.Value); cmd.Parameters.AddWithValue("$p", (int)item.Priority); cmd.Parameters.AddWithValue("$ll", (object?)item.LinkedListId ?? DBNull.Value);
                await cmd.ExecuteNonQueryAsync();
            }
            await ReplaceTagsAsync(c, tx, "ItemTags", "ItemId", item.Id, item.Tags);
            // Edited-today truth: an item write is a list edit. Same tx.
            await TouchListAsync(c, tx, item.ListId, now);
        });
        return item;
    }

    public async Task DeleteItemAsync(int id)
    {
        await InitializeAsync();
        int? listId = null;
        await using (var c0 = Open())
        {
            await using var q = c0.CreateCommand();
            q.CommandText = "SELECT ListId FROM ListItems WHERE Id=$id;";
            q.Parameters.AddWithValue("$id", id);
            var v = await q.ExecuteScalarAsync();
            if (v != null && v != DBNull.Value) listId = Convert.ToInt32(v);
        }
        if (listId == null) return;
        var now = _clock.GetUtcNow().UtcDateTime;
        var owner = listId.Value;
        await WriteAtomicallyAsync(async (c, tx, ct) =>
        {
            await using var cmd = Cmd(c, tx, "DELETE FROM ListItems WHERE Id=$id");
            cmd.Parameters.AddWithValue("$id", id);
            await cmd.ExecuteNonQueryAsync();
            await TouchListAsync(c, tx, owner, now);
        });
    }

    public async Task ReorderItemsAsync(int listId, IReadOnlyList<int> orderedItemIds)
    {
        var now = _clock.GetUtcNow().UtcDateTime;
        await WriteAtomicallyAsync(async (c, tx, ct) =>
        {
            for (int i = 0; i < orderedItemIds.Count; i++)
            {
                await using var cmd = Cmd(c, tx, "UPDATE ListItems SET SortOrder=$s WHERE Id=$id AND ListId=$l;");
                cmd.Parameters.AddWithValue("$s", i);
                cmd.Parameters.AddWithValue("$id", orderedItemIds[i]);
                cmd.Parameters.AddWithValue("$l", listId);
                await cmd.ExecuteNonQueryAsync();
            }
            await TouchListAsync(c, tx, listId, now);
        });
    }

    public async Task<IReadOnlyList<Category>> GetCategoriesAsync() { await InitializeAsync(); var result = new List<Category>(); await using var c = Open(); await using var cmd = c.CreateCommand(); cmd.CommandText = "SELECT * FROM Categories ORDER BY Name"; await using var r = await cmd.ExecuteReaderAsync(); while (await r.ReadAsync()) result.Add(new Category { Id = r.GetInt32(0), Name = r.GetString(1), ColorHex = r.GetString(2) }); return result; }
    public async Task<Category> SaveCategoryAsync(Category category) { await InitializeAsync(); if (string.IsNullOrWhiteSpace(category.Name)) throw new ArgumentException("Category name must not be empty."); category.Name = category.Name.Trim(); if (string.IsNullOrWhiteSpace(category.ColorHex)) category.ColorHex = "#DC2645"; await using var c = Open(); await using var cmd = c.CreateCommand(); if (category.Id == 0) { cmd.CommandText = "INSERT INTO Categories(Name,ColorHex) VALUES($n,$c); SELECT last_insert_rowid();"; } else { cmd.CommandText = "UPDATE Categories SET Name=$n,ColorHex=$c WHERE Id=$id; SELECT $id;"; cmd.Parameters.AddWithValue("$id", category.Id); } cmd.Parameters.AddWithValue("$n", category.Name); cmd.Parameters.AddWithValue("$c", category.ColorHex); category.Id = Convert.ToInt32(await cmd.ExecuteScalarAsync()); return category; }

    public async Task DeleteCategoryAsync(int id) => await WriteAtomicallyAsync(async (c, tx, ct) =>
    {
        await using var cmd = Cmd(c, tx, "UPDATE Lists SET CategoryId=NULL WHERE CategoryId=$id; DELETE FROM Categories WHERE Id=$id;");
        cmd.Parameters.AddWithValue("$id", id);
        await cmd.ExecuteNonQueryAsync();
    });

    public async Task<IReadOnlyList<PadList>> SearchListsAsync(string query) { var all = await GetListsAsync(true); return ListQuery.Search(all, query).ToList(); }

    // ---- Templates ----------------------------------------------------------

    private static readonly JsonSerializerOptions TemplateJson = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    public async Task<IReadOnlyList<ListTemplate>> GetTemplatesAsync()
    {
        await InitializeAsync(); var result = new List<ListTemplate>();
        await using var c = Open(); await using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT Id, Name, CreatedAt, Payload FROM Templates ORDER BY Name";
        await using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync())
        {
            var t = JsonSerializer.Deserialize<ListTemplate>(r.GetString(3), TemplateJson) ?? new ListTemplate();
            t.Id = r.GetInt32(0); t.Name = r.GetString(1); t.CreatedAt = P(r.GetString(2));
            t.Tags = TagSet.Normalize(t.Tags);
            foreach (var i in t.Items) i.Tags = TagSet.Normalize(i.Tags);
            result.Add(t);
        }
        return result;
    }
    public async Task<ListTemplate> SaveTemplateAsync(ListTemplate template)
    {
        await InitializeAsync();
        if (string.IsNullOrWhiteSpace(template.Name)) throw new ArgumentException("Template name must not be empty.");
        template.Name = template.Name.Trim();
        template.Tags = TagSet.Normalize(template.Tags);
        foreach (var i in template.Items) i.Tags = TagSet.Normalize(i.Tags);
        var payload = JsonSerializer.Serialize(template, TemplateJson);
        await using var c = Open(); await using var cmd = c.CreateCommand();
        if (template.Id == 0) { cmd.CommandText = "INSERT INTO Templates(Name,CreatedAt,Payload) VALUES($n,$c,$p); SELECT last_insert_rowid();"; }
        else { cmd.CommandText = "UPDATE Templates SET Name=$n,Payload=$p WHERE Id=$id; SELECT $id;"; cmd.Parameters.AddWithValue("$id", template.Id); }
        cmd.Parameters.AddWithValue("$n", template.Name); cmd.Parameters.AddWithValue("$c", F(template.CreatedAt)); cmd.Parameters.AddWithValue("$p", payload);
        template.Id = Convert.ToInt32(await cmd.ExecuteScalarAsync());
        return template;
    }
    public async Task DeleteTemplateAsync(int id) { await InitializeAsync(); await using var c = Open(); await using var cmd = c.CreateCommand(); cmd.CommandText = "DELETE FROM Templates WHERE Id=$id"; cmd.Parameters.AddWithValue("$id", id); await cmd.ExecuteNonQueryAsync(); }

    // ---- Whole-collection replace (backup restore) -------------------------
    // One connection, one transaction, timestamps preserved exactly. The
    // snapshot is fully validated by BackupService before this runs; a
    // failure here still rolls everything back.

    public async Task<RestoreReport> ReplaceAllAsync(BackupSnapshot snapshot, CancellationToken ct = default)
    {
        var report = new RestoreReport();
        var listIdMap = new Dictionary<int, int>();
        var pendingLinks = new List<(int NewItemId, int OldTargetListId, string ItemText)>();
        await WriteAtomicallyAsync(async (c, tx, token) =>
        {
            await using (var wipe = Cmd(c, tx, "DELETE FROM ItemTags; DELETE FROM ListTags; DELETE FROM ListItems; DELETE FROM Templates; DELETE FROM SavedViews; DELETE FROM Lists; DELETE FROM Categories;"))
                await wipe.ExecuteNonQueryAsync();

            // Defensive: a hand-made snapshot must not create two
            // Inboxes (the unique index would rightly reject it).
            var inboxSeen = false;
            foreach (var list in snapshot.Lists)
                if (list.IsInbox) { if (inboxSeen) list.IsInbox = false; inboxSeen = true; }
            var categoryIds = new Dictionary<int, int>();
            foreach (var cat in snapshot.Categories)
            {
                await using var cmd = Cmd(c, tx, "INSERT INTO Categories(Name,ColorHex) VALUES($n,$c); SELECT last_insert_rowid();");
                cmd.Parameters.AddWithValue("$n", cat.Name);
                cmd.Parameters.AddWithValue("$c", cat.ColorHex);
                categoryIds[cat.Id] = Convert.ToInt32(await cmd.ExecuteScalarAsync());
            }
            foreach (var list in snapshot.Lists)
            {
                var copy = new PadList
                {
                    Title = list.Title,
                    Description = list.Description,
                    CategoryId = list.CategoryId.HasValue && categoryIds.TryGetValue(list.CategoryId.Value, out var mapped) ? mapped : null,
                    IsPinned = list.IsPinned,
                    IsArchived = list.IsArchived,
                    IsHidden = list.IsHidden,
                    IsInbox = list.IsInbox,
                    CreatedAt = list.CreatedAt,
                    ModifiedAt = list.ModifiedAt,
                };
                var newListId = await InsertListRowAsync(c, tx, copy);
                listIdMap[list.Id] = newListId;
                await ReplaceTagsAsync(c, tx, "ListTags", "ListId", newListId, list.Tags);
                foreach (var item in list.Items.OrderBy(i => i.SortOrder))
                {
                    // Links are restored in a second pass below, once
                    // every list has its new ID. Rows go in unlinked.
                    var row = new ListItem { ListId = newListId, Text = item.Text, IsChecked = item.IsChecked, SortOrder = item.SortOrder, DueDate = item.DueDate, Priority = item.Priority };
                    var newItemId = await InsertItemRowAsync(c, tx, row);
                    await ReplaceTagsAsync(c, tx, "ItemTags", "ItemId", newItemId, item.Tags);
                    if (item.LinkedListId is int oldTarget) pendingLinks.Add((newItemId, oldTarget, item.Text));
                }
            }
            foreach (var t in snapshot.Templates)
            {
                var payload = JsonSerializer.Serialize(t, TemplateJson);
                await using var cmd = Cmd(c, tx, "INSERT INTO Templates(Name,CreatedAt,Payload) VALUES($n,$c,$p);");
                cmd.Parameters.AddWithValue("$n", t.Name);
                cmd.Parameters.AddWithValue("$c", F(t.CreatedAt));
                cmd.Parameters.AddWithValue("$p", payload);
                await cmd.ExecuteNonQueryAsync();
            }
            foreach (var v in snapshot.SavedViews)
            {
                var payload = JsonSerializer.Serialize(v, TemplateJson);
                await using var cmd = Cmd(c, tx, "INSERT INTO SavedViews(Name,IsPinned,Payload) VALUES($n,$p,$pl);");
                cmd.Parameters.AddWithValue("$n", v.Name);
                cmd.Parameters.AddWithValue("$p", v.IsPinned ? 1 : 0);
                cmd.Parameters.AddWithValue("$pl", payload);
                await cmd.ExecuteNonQueryAsync();
            }
            // Second pass: remap link edges by old -> new list IDs. A
            // target that is not part of this restore stays unlinked
            // and is named in the report — never attached by a
            // coincidental matching ID.
            foreach (var (newItemId, oldTarget, itemText) in pendingLinks)
            {
                if (listIdMap.TryGetValue(oldTarget, out var newTarget))
                {
                    await using var cmd = Cmd(c, tx, "UPDATE ListItems SET LinkedListId=$t WHERE Id=$id;");
                    cmd.Parameters.AddWithValue("$t", newTarget);
                    cmd.Parameters.AddWithValue("$id", newItemId);
                    await cmd.ExecuteNonQueryAsync();
                }
                else
                {
                    report.UnresolvedLinks++;
                    report.Notes.Add($"Item '{itemText}' linked to a list that is not in this backup; the link was left out.");
                }
            }
        }, ct);
        return report;
    }

    // ---- Inbox, paste, saved views (schema v4) ------------------------------

    /// <summary>Returns the one Inbox list, creating it lazily inside the
    /// same transaction when this is an explicit capture. Identity is the
    /// IsInbox flag; a user list titled "Inbox" is never commandeered.
    /// The unique partial index makes a second Inbox impossible; a
    /// constraint race falls back to reading the winner.</summary>
    public async Task<PadList> GetOrCreateInboxAsync()
    {
        await InitializeAsync();
        var existing = (await GetListsAsync(true)).FirstOrDefault(l => l.IsInbox);
        if (existing != null) return existing;
        try
        {
            var inbox = new PadList { Title = "Inbox", IsInbox = true };
            await SaveListAsync(inbox);
            return (await GetListWithItemsAsync(inbox.Id)) ?? inbox;
        }
        catch (SqliteException)
        {
            var winner = (await GetListsAsync(true)).FirstOrDefault(l => l.IsInbox);
            if (winner != null) return winner;
            throw;
        }
    }

    /// <summary>Appends parsed paste rows to a list in ONE transaction
    /// (the prompt's starter pattern): order and check state preserved,
    /// the parent ModifiedAt touched with the injected clock, and a
    /// failure anywhere inserts nothing.</summary>
    public async Task<IReadOnlyList<int>> AppendItemsAsync(int listId, IReadOnlyList<PastedRow> rows, CancellationToken ct = default)
    {
        if (rows.Count == 0) return Array.Empty<int>();
        var now = _clock.GetUtcNow().UtcDateTime;
        return await WriteAtomicallyAsync(async (c, tx, token) =>
        {
            await using var allocate = Cmd(c, tx, "SELECT COALESCE(MAX(SortOrder), -1) + 1 FROM ListItems WHERE ListId = $list;");
            allocate.Parameters.AddWithValue("$list", listId);
            var next = Convert.ToInt64(await allocate.ExecuteScalarAsync(token));
            var inserted = new List<int>();
            await using var insert = Cmd(c, tx, "INSERT INTO ListItems(ListId, Text, IsChecked, SortOrder) VALUES ($list, $text, $checked, $sort); SELECT last_insert_rowid();");
            insert.Parameters.AddWithValue("$list", listId);
            var text = insert.Parameters.Add("$text", SqliteType.Text);
            var check = insert.Parameters.Add("$checked", SqliteType.Integer);
            var sort = insert.Parameters.Add("$sort", SqliteType.Integer);
            foreach (var row in rows)
            {
                text.Value = row.Text;
                check.Value = row.IsChecked ? 1 : 0;
                sort.Value = next++;
                inserted.Add(Convert.ToInt32(await insert.ExecuteScalarAsync(token)));
            }
            await TouchListAsync(c, tx, listId, now);
            return inserted;
        }, ct);
    }

    /// <summary>Creates a list and all its items in one transaction
    /// (template instantiation and new runs are never half-written).</summary>
    public async Task<PadList> CreateListWithItemsAsync(PadList list, IReadOnlyList<ListItem> items, CancellationToken ct = default)
    {
        list.Title = ListQuery.NormalizeTitle(list.Title);
        list.Tags = TagSet.Normalize(list.Tags);
        var now = _clock.GetUtcNow().UtcDateTime;
        if (list.CreatedAt == default) list.CreatedAt = now;
        list.ModifiedAt = now;
        await WriteAtomicallyAsync(async (c, tx, token) =>
        {
            list.Id = await InsertListRowAsync(c, tx, list);
            await ReplaceTagsAsync(c, tx, "ListTags", "ListId", list.Id, list.Tags);
            var order = 0;
            foreach (var item in items)
            {
                item.ListId = list.Id;
                item.SortOrder = order++;
                item.Tags = TagSet.Normalize(item.Tags);
                item.Id = await InsertItemRowAsync(c, tx, item);
                await ReplaceTagsAsync(c, tx, "ItemTags", "ItemId", item.Id, item.Tags);
                list.Items.Add(item);
            }
        }, ct);
        return list;
    }

    /// <summary>Restore-as-copy: see the interface contract. Everything
    /// lands in one transaction; the report names merges and any link
    /// whose target is outside the copy set.</summary>
    public async Task<RestoreReport> ImportSnapshotAsCopyAsync(BackupSnapshot snapshot, CancellationToken ct = default)
    {
        var report = new RestoreReport();
        await WriteAtomicallyAsync(async (c, tx, token) =>
        {
            // Live state, read inside the transaction.
            var liveCategories = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            await using (var q = Cmd(c, tx, "SELECT Id, Name FROM Categories;"))
            await using (var r = await q.ExecuteReaderAsync(token))
                while (await r.ReadAsync(token)) liveCategories[r.GetString(1)] = r.GetInt32(0);
            int? liveInboxId = null;
            await using (var q = Cmd(c, tx, "SELECT Id FROM Lists WHERE IsInbox=1;"))
            { var v = await q.ExecuteScalarAsync(token); if (v != null) liveInboxId = Convert.ToInt32(v); }

            var categoryMap = new Dictionary<int, int>();
            foreach (var cat in snapshot.Categories)
            {
                if (liveCategories.TryGetValue(cat.Name, out var existingId)) { categoryMap[cat.Id] = existingId; continue; }
                await using var cmd = Cmd(c, tx, "INSERT INTO Categories(Name,ColorHex) VALUES($n,$c); SELECT last_insert_rowid();");
                cmd.Parameters.AddWithValue("$n", cat.Name);
                cmd.Parameters.AddWithValue("$c", cat.ColorHex);
                categoryMap[cat.Id] = Convert.ToInt32(await cmd.ExecuteScalarAsync(token));
                liveCategories[cat.Name] = categoryMap[cat.Id];
            }

            var listMap = new Dictionary<int, int>();
            var inboxCopied = liveInboxId != null;
            var pendingLinks = new List<(int NewItemId, int OldTargetListId, string ItemText)>();
            foreach (var list in snapshot.Lists)
            {
                var mergeIntoInbox = list.IsInbox && liveInboxId is int;
                int targetListId;
                if (mergeIntoInbox)
                {
                    // Never a second Inbox: the copy's Inbox items join
                    // the live Inbox, and links to it resolve there.
                    targetListId = liveInboxId!.Value;
                    listMap[list.Id] = targetListId;
                    report.Notes.Add("The backup's Inbox was merged into your Inbox.");
                }
                else
                {
                    var copy = new PadList
                    {
                        Title = list.Title,
                        Description = list.Description,
                        CategoryId = list.CategoryId.HasValue && categoryMap.TryGetValue(list.CategoryId.Value, out var mc) ? mc : null,
                        IsPinned = list.IsPinned,
                        IsArchived = list.IsArchived,
                        IsHidden = list.IsHidden,
                        // A hand-made snapshot with two Inboxes: the
                        // first copy keeps the flag, later ones do not.
                        IsInbox = list.IsInbox && !inboxCopied,
                        CreatedAt = list.CreatedAt,
                        ModifiedAt = list.ModifiedAt,
                    };
                    if (copy.IsInbox) inboxCopied = true;
                    targetListId = await InsertListRowAsync(c, tx, copy);
                    listMap[list.Id] = targetListId;
                    await ReplaceTagsAsync(c, tx, "ListTags", "ListId", targetListId, list.Tags);
                }
                var order = 0;
                if (mergeIntoInbox)
                {
                    await using var q = Cmd(c, tx, "SELECT COALESCE(MAX(SortOrder), -1) + 1 FROM ListItems WHERE ListId=$l;");
                    q.Parameters.AddWithValue("$l", targetListId);
                    order = Convert.ToInt32(await q.ExecuteScalarAsync(token));
                }
                foreach (var item in list.Items.OrderBy(i => i.SortOrder))
                {
                    var row = new ListItem { ListId = targetListId, Text = item.Text, IsChecked = item.IsChecked, SortOrder = mergeIntoInbox ? order++ : item.SortOrder, DueDate = item.DueDate, Priority = item.Priority };
                    var newItemId = await InsertItemRowAsync(c, tx, row);
                    await ReplaceTagsAsync(c, tx, "ItemTags", "ItemId", newItemId, item.Tags);
                    if (item.LinkedListId is int oldTarget) pendingLinks.Add((newItemId, oldTarget, item.Text));
                }
            }
            foreach (var (newItemId, oldTarget, itemText) in pendingLinks)
            {
                if (listMap.TryGetValue(oldTarget, out var newTarget))
                {
                    await using var cmd = Cmd(c, tx, "UPDATE ListItems SET LinkedListId=$t WHERE Id=$id;");
                    cmd.Parameters.AddWithValue("$t", newTarget);
                    cmd.Parameters.AddWithValue("$id", newItemId);
                    await cmd.ExecuteNonQueryAsync(token);
                }
                else
                {
                    report.UnresolvedLinks++;
                    report.Notes.Add($"Item '{itemText}' linked to a list outside this backup; the link was left out.");
                }
            }
            foreach (var t in snapshot.Templates)
            {
                var payload = JsonSerializer.Serialize(t, TemplateJson);
                await using var cmd = Cmd(c, tx, "INSERT INTO Templates(Name,CreatedAt,Payload) VALUES($n,$c,$p);");
                cmd.Parameters.AddWithValue("$n", t.Name);
                cmd.Parameters.AddWithValue("$c", F(t.CreatedAt));
                cmd.Parameters.AddWithValue("$p", payload);
                await cmd.ExecuteNonQueryAsync(token);
            }
            foreach (var v in snapshot.SavedViews)
            {
                var copy = new SavedView
                {
                    Name = v.Name,
                    IsPinned = v.IsPinned,
                    Query = v.Query,
                    Tag = v.Tag,
                    Filter = v.Filter,
                    IncludeArchived = v.IncludeArchived,
                    IsDueView = v.IsDueView,
                    CategoryId = v.CategoryId.HasValue && categoryMap.TryGetValue(v.CategoryId.Value, out var vc) ? vc : null,
                };
                if (v.CategoryId.HasValue && copy.CategoryId == null)
                    report.Notes.Add($"View '{v.Name}' lost its category filter (the category was not in the backup).");
                var payload = JsonSerializer.Serialize(copy, TemplateJson);
                await using var cmd = Cmd(c, tx, "INSERT INTO SavedViews(Name,IsPinned,Payload) VALUES($n,$p,$pl);");
                cmd.Parameters.AddWithValue("$n", copy.Name);
                cmd.Parameters.AddWithValue("$p", copy.IsPinned ? 1 : 0);
                cmd.Parameters.AddWithValue("$pl", payload);
                await cmd.ExecuteNonQueryAsync(token);
            }
        }, ct);
        return report;
    }

    public async Task<IReadOnlyList<SavedView>> GetSavedViewsAsync()
    {
        await InitializeAsync(); var result = new List<SavedView>();
        await using var c = Open(); await using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT Id, Payload FROM SavedViews ORDER BY IsPinned DESC, Name";
        await using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync())
        {
            var v = JsonSerializer.Deserialize<SavedView>(r.GetString(1), TemplateJson) ?? new SavedView();
            v.Id = r.GetInt32(0);
            result.Add(v);
        }
        return result;
    }

    public async Task<SavedView> SaveSavedViewAsync(SavedView view)
    {
        await InitializeAsync();
        if (string.IsNullOrWhiteSpace(view.Name)) throw new ArgumentException("View name must not be empty.");
        view.Name = view.Name.Trim();
        var payload = JsonSerializer.Serialize(view, TemplateJson);
        await using var c = Open(); await using var cmd = c.CreateCommand();
        if (view.Id == 0) { cmd.CommandText = "INSERT INTO SavedViews(Name,IsPinned,Payload) VALUES($n,$p,$pl); SELECT last_insert_rowid();"; }
        else { cmd.CommandText = "UPDATE SavedViews SET Name=$n,IsPinned=$p,Payload=$pl WHERE Id=$id; SELECT $id;"; cmd.Parameters.AddWithValue("$id", view.Id); }
        cmd.Parameters.AddWithValue("$n", view.Name); cmd.Parameters.AddWithValue("$p", view.IsPinned ? 1 : 0); cmd.Parameters.AddWithValue("$pl", payload);
        view.Id = Convert.ToInt32(await cmd.ExecuteScalarAsync());
        return view;
    }

    public async Task DeleteSavedViewAsync(int id) { await InitializeAsync(); await using var c = Open(); await using var cmd = c.CreateCommand(); cmd.CommandText = "DELETE FROM SavedViews WHERE Id=$id"; cmd.Parameters.AddWithValue("$id", id); await cmd.ExecuteNonQueryAsync(); }

    // ---- Linked checklists (schema v5) ------------------------------------

    /// <summary>Links an item to another checklist. The guard and the
    /// write share one transaction: self-links and any cycle (checked
    /// with the prompt's recursive reachability walk from the target
    /// back to the source list) are rejected before the edge is set.</summary>
    public async Task LinkItemAsync(int itemId, int targetListId, CancellationToken ct = default)
    {
        await WriteAtomicallyAsync(async (c, tx, token) =>
        {
            int sourceListId;
            await using (var q = Cmd(c, tx, "SELECT ListId FROM ListItems WHERE Id=$id;"))
            {
                q.Parameters.AddWithValue("$id", itemId);
                var v = await q.ExecuteScalarAsync(token);
                if (v == null) throw new InvalidOperationException("That item no longer exists.");
                sourceListId = Convert.ToInt32(v);
            }
            await using (var q = Cmd(c, tx, "SELECT COUNT(*) FROM Lists WHERE Id=$id;"))
            {
                q.Parameters.AddWithValue("$id", targetListId);
                if (Convert.ToInt64(await q.ExecuteScalarAsync(token)) == 0)
                    throw new InvalidOperationException("That checklist no longer exists.");
            }
            if (sourceListId == targetListId)
                throw new InvalidOperationException("An item cannot link to its own list.");
            const string cycleSql = """
                WITH RECURSIVE reach(id) AS (
                  SELECT $target
                  UNION ALL
                  SELECT li.LinkedListId
                  FROM ListItems li JOIN reach ON li.ListId = reach.id
                  WHERE li.LinkedListId IS NOT NULL)
                SELECT COUNT(*) FROM reach WHERE id = $source;
                """;
            await using (var q = Cmd(c, tx, cycleSql))
            {
                q.Parameters.AddWithValue("$target", targetListId);
                q.Parameters.AddWithValue("$source", sourceListId);
                if (Convert.ToInt64(await q.ExecuteScalarAsync(token)) > 0)
                    throw new InvalidOperationException("That link would create a loop of checklists.");
            }
            await using var cmd = Cmd(c, tx, "UPDATE ListItems SET LinkedListId=$t WHERE Id=$id;");
            cmd.Parameters.AddWithValue("$t", targetListId);
            cmd.Parameters.AddWithValue("$id", itemId);
            await cmd.ExecuteNonQueryAsync(token);
            await TouchListAsync(c, tx, sourceListId, _clock.GetUtcNow().UtcDateTime);
        }, ct);
    }

    public async Task UnlinkItemAsync(int itemId, CancellationToken ct = default)
    {
        await WriteAtomicallyAsync(async (c, tx, token) =>
        {
            int? sourceListId = null;
            await using (var q = Cmd(c, tx, "SELECT ListId FROM ListItems WHERE Id=$id;"))
            {
                q.Parameters.AddWithValue("$id", itemId);
                var v = await q.ExecuteScalarAsync(token);
                if (v != null) sourceListId = Convert.ToInt32(v);
            }
            await using var cmd = Cmd(c, tx, "UPDATE ListItems SET LinkedListId=NULL WHERE Id=$id;");
            cmd.Parameters.AddWithValue("$id", itemId);
            await cmd.ExecuteNonQueryAsync(token);
            if (sourceListId is int id) await TouchListAsync(c, tx, id, _clock.GetUtcNow().UtcDateTime);
        }, ct);
    }

    /// <summary>Turns an item into a checklist: creates the new list
    /// (titled with the item's text) and links the item to it, in one
    /// transaction.</summary>
    public async Task<PadList> ConvertItemToChecklistAsync(int itemId, CancellationToken ct = default)
    {
        var now = _clock.GetUtcNow().UtcDateTime;
        return await WriteAtomicallyAsync(async (c, tx, token) =>
        {
            string text; int sourceListId;
            await using (var q = Cmd(c, tx, "SELECT Text, ListId FROM ListItems WHERE Id=$id;"))
            {
                q.Parameters.AddWithValue("$id", itemId);
                await using var r = await q.ExecuteReaderAsync(token);
                if (!await r.ReadAsync(token)) throw new InvalidOperationException("That item no longer exists.");
                text = r.GetString(0); sourceListId = r.GetInt32(1);
            }
            var created = new PadList { Title = text, CreatedAt = now, ModifiedAt = now };
            var newListId = await InsertListRowAsync(c, tx, created);
            created.Id = newListId;
            await using var cmd = Cmd(c, tx, "UPDATE ListItems SET LinkedListId=$t WHERE Id=$id;");
            cmd.Parameters.AddWithValue("$t", newListId);
            cmd.Parameters.AddWithValue("$id", itemId);
            await cmd.ExecuteNonQueryAsync(token);
            await TouchListAsync(c, tx, sourceListId, now);
            return created;
        }, ct);
    }

    /// <summary>One grouped query for a target's progress — never one
    /// query per row.</summary>
    public async Task<(int Done, int Total)> GetLinkedProgressAsync(int listId)
    {
        await InitializeAsync();
        await using var c = Open(); await using var cmd = c.CreateCommand();
        cmd.CommandText = "SELECT COALESCE(SUM(IsChecked),0), COUNT(*) FROM ListItems WHERE ListId=$id;";
        cmd.Parameters.AddWithValue("$id", listId);
        await using var r = await cmd.ExecuteReaderAsync();
        await r.ReadAsync();
        return (r.GetInt32(0), r.GetInt32(1));
    }

    // ---- Raw database export / import --------------------------------------
    // Export is a consistent snapshot (VACUUM INTO a sibling temp file,
    // then a move into place). Import validates a staged copy before it
    // may replace the live database; a foreign or newer file is refused
    // before current data changes.

    public async Task ExportAsync(string dest)
    {
        await InitializeAsync();
        var full = Path.GetFullPath(dest);
        var dir = Path.GetDirectoryName(full)!;
        Directory.CreateDirectory(dir);
        var temp = Path.Combine(dir, Path.GetFileName(full) + ".tmp-" + Guid.NewGuid().ToString("N"));
        try
        {
            await using var c = Open();
            await using var cmd = c.CreateCommand();
            cmd.CommandText = "VACUUM INTO $path;";
            cmd.Parameters.AddWithValue("$path", temp);
            await cmd.ExecuteNonQueryAsync();
            File.Move(temp, full, overwrite: true);
        }
        finally { try { if (File.Exists(temp)) File.Delete(temp); } catch { } }
    }

    public async Task ImportAsync(string src)
    {
        if (!File.Exists(src)) throw new FileNotFoundException(src);
        ValidateDatabaseFile(src);
        Directory.CreateDirectory(Path.GetDirectoryName(_dbPath)!);
        var staged = _dbPath + ".importing";
        File.Copy(src, staged, overwrite: true);
        try
        {
            SqliteConnection.ClearAllPools();
            foreach (var sidecar in new[] { _dbPath + "-wal", _dbPath + "-shm" })
                try { if (File.Exists(sidecar)) File.Delete(sidecar); } catch { }
            File.Move(staged, _dbPath, overwrite: true);
        }
        finally { try { if (File.Exists(staged)) File.Delete(staged); } catch { } }
        await InitializeAsync();
    }

    /// <summary>Opens a candidate database read-only and proves it is a
    /// ListPad database this build can read: integrity OK, the core tables
    /// present, and a schema version no newer than this build.</summary>
    internal void ValidateDatabaseFile(string path)
    {
        try
        {
            using var c = new SqliteConnection($"Data Source={path};Mode=ReadOnly");
            c.Open();
            using var cmd = c.CreateCommand();
            cmd.CommandText = "PRAGMA integrity_check;";
            if (!string.Equals(Convert.ToString(cmd.ExecuteScalar()), "ok", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("The file is not a sound SQLite database.");
            cmd.CommandText = "PRAGMA user_version;";
            var version = Convert.ToInt32(cmd.ExecuteScalar());
            if (version > MaxKnownVersion)
                throw new InvalidDataException($"The file uses database schema version {version}, which is newer than this ListPad understands ({MaxKnownVersion}). It was not imported.");
            cmd.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name IN ('Categories','Lists','ListItems');";
            if (Convert.ToInt32(cmd.ExecuteScalar()) != 3)
                throw new InvalidDataException("The file is not a ListPad database: its core tables are missing.");
        }
        catch (InvalidDataException) { throw; }
        catch (Exception ex) when (ex is SqliteException or IOException or InvalidOperationException)
        {
            throw new InvalidDataException("The file is not a readable ListPad database.", ex);
        }
    }
}

using Microsoft.Data.Sqlite;
namespace ListPad.Core.Services;

/// <summary>One ordered schema migration step. <see cref="Version"/> is the
/// schema version the database reaches after the step runs.</summary>
public sealed record MigrationStep(int Version, string Name, Func<SqliteConnection, Task> Apply);

/// <summary>
/// The formal migration framework (v0.2.0). Rules:
/// - The base CREATE statements in <see cref="SqliteDataService"/> stay
///   frozen at the v1 shape. New schema arrives only as a new step here.
/// - Steps run in version order, each in its own transaction together with
///   the <c>PRAGMA user_version</c> bump, so a failed step rolls back and
///   leaves the database at the previous version, untouched.
/// - Before the first pending step runs on an existing database, the data
///   service writes a one-time safety copy next to the database
///   (<c>.pre-migration-v{n}.bak</c>).
/// </summary>
public static class SchemaMigrations
{
    public const int CurrentVersion = 5;

    public static IReadOnlyList<MigrationStep> All { get; } = new List<MigrationStep>
    {
        new(2, "Lists.IsHidden (hide lists)", async c =>
        {
            if (!await ColumnExistsAsync(c, "Lists", "IsHidden"))
                await ExecAsync(c, "ALTER TABLE Lists ADD COLUMN IsHidden INTEGER NOT NULL DEFAULT 0;");
        }),
        new(3, "Tags and templates", async c =>
        {
            await ExecAsync(c, @"
CREATE TABLE IF NOT EXISTS ListTags(ListId INTEGER NOT NULL REFERENCES Lists(Id) ON DELETE CASCADE, Tag TEXT NOT NULL, PRIMARY KEY(ListId, Tag));
CREATE TABLE IF NOT EXISTS ItemTags(ItemId INTEGER NOT NULL REFERENCES ListItems(Id) ON DELETE CASCADE, Tag TEXT NOT NULL, PRIMARY KEY(ItemId, Tag));
CREATE TABLE IF NOT EXISTS Templates(Id INTEGER PRIMARY KEY AUTOINCREMENT, Name TEXT NOT NULL, CreatedAt TEXT NOT NULL, Payload TEXT NOT NULL);
CREATE INDEX IF NOT EXISTS IX_ListTags_Tag ON ListTags(Tag);
CREATE INDEX IF NOT EXISTS IX_ItemTags_Tag ON ItemTags(Tag);");
        }),
        new(4, "Inbox flag and saved views", async c =>
        {
            if (!await ColumnExistsAsync(c, "Lists", "IsInbox"))
                await ExecAsync(c, "ALTER TABLE Lists ADD COLUMN IsInbox INTEGER NOT NULL DEFAULT 0;");
            // At most one Inbox per database, enforced by the index —
            // identity is the flag, never the title.
            await ExecAsync(c, @"
CREATE UNIQUE INDEX IF NOT EXISTS IX_Lists_Inbox ON Lists(IsInbox) WHERE IsInbox = 1;
CREATE TABLE IF NOT EXISTS SavedViews(Id INTEGER PRIMARY KEY AUTOINCREMENT, Name TEXT NOT NULL, IsPinned INTEGER NOT NULL DEFAULT 0, Payload TEXT NOT NULL);");
        }),
        new(5, "Linked checklists", async c =>
        {
            if (!await ColumnExistsAsync(c, "ListItems", "LinkedListId"))
                await ExecAsync(c, "ALTER TABLE ListItems ADD COLUMN LinkedListId INTEGER REFERENCES Lists(Id) ON DELETE SET NULL;");
            await ExecAsync(c, "CREATE INDEX IF NOT EXISTS IX_ListItems_LinkedList ON ListItems(LinkedListId) WHERE LinkedListId IS NOT NULL;");
        }),
    };

    internal static async Task ExecAsync(SqliteConnection c, string sql)
    {
        await using var cmd = c.CreateCommand();
        cmd.CommandText = sql;
        await cmd.ExecuteNonQueryAsync();
    }

    internal static async Task<bool> ColumnExistsAsync(SqliteConnection c, string table, string column)
    {
        await using var cmd = c.CreateCommand();
        cmd.CommandText = $"PRAGMA table_info({table});";
        await using var r = await cmd.ExecuteReaderAsync();
        while (await r.ReadAsync())
            if (string.Equals(r.GetString(1), column, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }
}

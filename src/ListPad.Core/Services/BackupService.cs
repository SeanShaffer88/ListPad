using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ListPad.Core.Models;
namespace ListPad.Core.Services;

/// <summary>
/// The current (schema 3+) backup document. Schema history:
/// - schema 1 (v0.1.3): <c>app</c> marker, <c>exportedAtUtc</c>,
///   <c>categories</c>, <c>lists</c> (each with its <c>items</c>),
///   <c>settings</c>. No checksum, no templates, no tags.
/// - schema 2 (v0.2.0): adds <c>templates</c>, tags, and a <c>checksum</c>
///   (SHA-256 of the snapshot serialized with the checksum field empty).
/// - schema 3 (desk redesign): adds the Inbox flag, item list links, and
///   saved views.
///
/// BACKWARD-COMPATIBILITY RULE: the schema 2 checksum is computed over a
/// reserialization of the typed snapshot, so adding a property to the
/// live models would change the bytes and break every genuine v0.2.x
/// backup. Schema 1/2 files are therefore read and verified ONLY through
/// the frozen <see cref="BackupV2"/> DTOs, which mirror the v0.2.1 model
/// shape exactly (property order, null handling, date format). Never add
/// fields to those DTOs. Genuine v1/v2 fixtures live in the test project
/// and guard this rule.
/// </summary>
public sealed class BackupSnapshot
{
    public string App { get; set; } = "ListPad";
    public int SchemaVersion { get; set; } = BackupService.CurrentSchemaVersion;
    public DateTime ExportedAtUtc { get; set; }
    public string? Checksum { get; set; }
    public List<Category> Categories { get; set; } = new();
    public List<PadList> Lists { get; set; } = new();
    public List<ListTemplate> Templates { get; set; } = new();
    /// <summary>Saved views (schema 3). Older schemas have none.</summary>
    public List<SavedView> SavedViews { get; set; } = new();
    public AppSettings? Settings { get; set; }
}

/// <summary>Frozen v0.2.1 backup shapes. See the rule on
/// <see cref="BackupSnapshot"/>. These types exist only so genuine
/// schema 1/2 backups keep verifying byte-for-byte.</summary>
internal static class BackupV2
{
    public sealed class Snapshot
    {
        public string App { get; set; } = "ListPad";
        public int SchemaVersion { get; set; } = 2;
        public DateTime ExportedAtUtc { get; set; }
        public string? Checksum { get; set; }
        public List<Category> Categories { get; set; } = new();
        public List<List> Lists { get; set; } = new();
        public List<Template> Templates { get; set; } = new();
        public Settings? Settings { get; set; }
    }
    public sealed class Category
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public string ColorHex { get; set; } = "#DC2645";
    }
    public sealed class List
    {
        public int Id { get; set; }
        public string Title { get; set; } = string.Empty;
        public string? Description { get; set; }
        public int? CategoryId { get; set; }
        public bool IsPinned { get; set; }
        public bool IsArchived { get; set; }
        public bool IsHidden { get; set; }
        public DateTime CreatedAt { get; set; }
        public DateTime ModifiedAt { get; set; }
        public List<string> Tags { get; set; } = new();
        public List<Item> Items { get; set; } = new();
    }
    public sealed class Item
    {
        public int Id { get; set; }
        public int ListId { get; set; }
        public string Text { get; set; } = string.Empty;
        public bool IsChecked { get; set; }
        public int SortOrder { get; set; }
        public DateTime? DueDate { get; set; }
        public Priority Priority { get; set; } = Priority.Normal;
        public List<string> Tags { get; set; } = new();
    }
    public sealed class Template
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; }
        public string Title { get; set; } = string.Empty;
        public string? Description { get; set; }
        public List<string> Tags { get; set; } = new();
        public List<TemplateItem> Items { get; set; } = new();
    }
    public sealed class TemplateItem
    {
        public string Text { get; set; } = string.Empty;
        public Priority Priority { get; set; } = Priority.Normal;
        public List<string> Tags { get; set; } = new();
    }
    public sealed class Settings
    {
        public int SchemaVersion { get; set; } = 2;
        public bool IsGridView { get; set; }
        public bool ShowHidden { get; set; }
        public string Theme { get; set; } = "CharcoalCrimson";
        public bool AutoBackupEnabled { get; set; }
        public string? AutoBackupFolder { get; set; }
        public DateTime? AutoBackupLastUtc { get; set; }
        public int? SelectedCategoryId { get; set; }
        public string SmartFilter { get; set; } = "All";
    }

    public static Snapshot FromCurrent(BackupSnapshot s) => new()
    {
        App = s.App,
        SchemaVersion = 2,
        ExportedAtUtc = s.ExportedAtUtc,
        Checksum = s.Checksum,
        Categories = s.Categories.Select(c => new Category { Id = c.Id, Name = c.Name, ColorHex = c.ColorHex }).ToList(),
        Lists = s.Lists.Select(l => new List
        {
            Id = l.Id, Title = l.Title, Description = l.Description, CategoryId = l.CategoryId,
            IsPinned = l.IsPinned, IsArchived = l.IsArchived, IsHidden = l.IsHidden,
            CreatedAt = l.CreatedAt, ModifiedAt = l.ModifiedAt, Tags = l.Tags.ToList(),
            Items = l.Items.Select(i => new Item { Id = i.Id, ListId = i.ListId, Text = i.Text, IsChecked = i.IsChecked, SortOrder = i.SortOrder, DueDate = i.DueDate, Priority = i.Priority, Tags = i.Tags.ToList() }).ToList(),
        }).ToList(),
        Templates = s.Templates.Select(t => new Template
        {
            Id = t.Id, Name = t.Name, CreatedAt = t.CreatedAt, Title = t.Title, Description = t.Description, Tags = t.Tags.ToList(),
            Items = t.Items.Select(i => new TemplateItem { Text = i.Text, Priority = i.Priority, Tags = i.Tags.ToList() }).ToList(),
        }).ToList(),
        Settings = s.Settings == null ? null : new Settings
        {
            SchemaVersion = s.Settings.SchemaVersion, IsGridView = s.Settings.IsGridView, ShowHidden = s.Settings.ShowHidden,
            Theme = s.Settings.Theme, AutoBackupEnabled = s.Settings.AutoBackupEnabled, AutoBackupFolder = s.Settings.AutoBackupFolder,
            AutoBackupLastUtc = s.Settings.AutoBackupLastUtc, SelectedCategoryId = s.Settings.SelectedCategoryId, SmartFilter = s.Settings.SmartFilter,
        },
    };

    public static BackupSnapshot ToCurrent(Snapshot s) => new()
    {
        App = s.App,
        SchemaVersion = s.SchemaVersion,
        ExportedAtUtc = s.ExportedAtUtc,
        Checksum = s.Checksum,
        Categories = s.Categories.Select(c => new Models.Category { Id = c.Id, Name = c.Name, ColorHex = c.ColorHex }).ToList(),
        Lists = s.Lists.Select(l => new PadList
        {
            Id = l.Id, Title = l.Title, Description = l.Description, CategoryId = l.CategoryId,
            IsPinned = l.IsPinned, IsArchived = l.IsArchived, IsHidden = l.IsHidden,
            CreatedAt = l.CreatedAt, ModifiedAt = l.ModifiedAt, Tags = l.Tags.ToList(),
            Items = l.Items.Select(i => new ListItem { Id = i.Id, ListId = i.ListId, Text = i.Text, IsChecked = i.IsChecked, SortOrder = i.SortOrder, DueDate = i.DueDate, Priority = i.Priority, Tags = i.Tags.ToList() }).ToList(),
        }).ToList(),
        Templates = s.Templates.Select(t => new ListTemplate
        {
            Id = t.Id, Name = t.Name, CreatedAt = t.CreatedAt, Title = t.Title, Description = t.Description, Tags = t.Tags.ToList(),
            Items = t.Items.Select(i => new Models.TemplateItem { Text = i.Text, Priority = i.Priority, Tags = i.Tags.ToList() }).ToList(),
        }).ToList(),
        Settings = s.Settings == null ? null : new AppSettings
        {
            SchemaVersion = s.Settings.SchemaVersion, IsGridView = s.Settings.IsGridView, ShowHidden = s.Settings.ShowHidden,
            Theme = s.Settings.Theme, AutoBackupEnabled = s.Settings.AutoBackupEnabled, AutoBackupFolder = s.Settings.AutoBackupFolder,
            AutoBackupLastUtc = s.Settings.AutoBackupLastUtc, SelectedCategoryId = s.Settings.SelectedCategoryId, SmartFilter = s.Settings.SmartFilter,
        },
    };
}

/// <summary>
/// Backup / restore as a single ZIP holding one JSON snapshot
/// (<see cref="EntryName"/>). Restore is validate-first and atomic: the
/// ZIP is opened, size-capped, parsed, checksum-checked, and
/// shape-checked completely before any existing data is touched, and the
/// replace itself runs in one transaction, so a bad, incompatible, or
/// half-written restore leaves the current database alone.
/// </summary>
public sealed class BackupService
{
    /// <summary>Schema 3 (desk redesign) is the first format written
    /// from the live models: it adds the Inbox flag, item links, and
    /// saved views. Schemas 1/2 still read through the frozen DTOs.</summary>
    public const int CurrentSchemaVersion = 3;
    public const string EntryName = "backup.json";
    /// <summary>Hard cap on the inflated backup.json size.</summary>
    public const long MaxJsonBytes = 64_000_000;
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    private readonly IDataService _data;
    public BackupService(IDataService data) => _data = data;

    public async Task ExportAsync(string zipPath, AppSettings? settings = null)
    {
        var snapshot = new BackupSnapshot
        {
            SchemaVersion = CurrentSchemaVersion,
            ExportedAtUtc = DateTime.UtcNow,
            Categories = (await _data.GetCategoriesAsync()).ToList(),
            Lists = (await _data.GetListsAsync(true)).ToList(),
            Templates = (await _data.GetTemplatesAsync()).ToList(),
            SavedViews = (await _data.GetSavedViewsAsync()).ToList(),
            Settings = settings,
        };
        snapshot.Checksum = ComputeChecksum(snapshot);
        var full = Path.GetFullPath(zipPath);
        var dir = Path.GetDirectoryName(full);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        // Publish safely: write a sibling temp file, close it, flush,
        // re-read and validate it, then move it into place WITHOUT
        // overwriting. An existing destination is never deleted first;
        // the caller picks a new name. A failed export leaves any old
        // backup untouched.
        var temp = full + ".tmp-" + Guid.NewGuid().ToString("N");
        try
        {
            await using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                using var archive = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true);
                var entry = archive.CreateEntry(EntryName, CompressionLevel.Optimal);
                await using var entryStream = entry.Open();
                await JsonSerializer.SerializeAsync(entryStream, snapshot, JsonOptions);
                await entryStream.FlushAsync();
            }
            ReadAndValidate(temp); // Prove the file on disk is a sound backup.
            if (File.Exists(full))
                throw new IOException($"A backup already exists at '{zipPath}'. Pick a new name; the old backup was left untouched.");
            File.Move(temp, full);
        }
        finally { try { if (File.Exists(temp)) File.Delete(temp); } catch { } }
    }

    /// <summary>Imports a backup, replacing all current lists, categories,
    /// and templates in one transaction. Returns the settings stored in
    /// the backup, if any. Throws <see cref="InvalidDataException"/> for
    /// any malformed, foreign, incompatible, or checksum-failing file,
    /// before any data is changed.</summary>
    public async Task<AppSettings?> ImportAsync(string zipPath)
    {
        var snapshot = ReadAndValidate(zipPath);
        await _data.ReplaceAllAsync(snapshot);
        return snapshot.Settings;
    }

    /// <summary>Reads and fully validates a backup without changing any
    /// data. Used by the restore dialog (show what a backup holds before
    /// anything is replaced) and by export (prove the written file).</summary>
    public BackupSnapshot ReadAndValidate(string zipPath)
    {
        if (!File.Exists(zipPath)) throw new FileNotFoundException("Backup file not found.", zipPath);
        byte[] json;
        try
        {
            using var archive = ZipFile.OpenRead(zipPath);
            var entries = archive.Entries.Where(e => string.Equals(e.Name, EntryName, StringComparison.Ordinal)).ToList();
            if (entries.Count == 0) throw new InvalidDataException($"Not a ListPad backup: '{EntryName}' is missing from the ZIP.");
            if (entries.Count > 1) throw new InvalidDataException($"Not a ListPad backup: the ZIP holds {entries.Count} '{EntryName}' entries.");
            var entry = entries[0];
            if (entry.Length > MaxJsonBytes) throw new InvalidDataException("Not a ListPad backup: the snapshot is unreasonably large.");
            using var stream = entry.Open();
            using var ms = new MemoryStream();
            var buffer = new byte[81920];
            int read;
            long total = 0;
            while ((read = stream.Read(buffer, 0, buffer.Length)) > 0)
            {
                total += read;
                if (total > MaxJsonBytes) throw new InvalidDataException("Not a ListPad backup: the snapshot is unreasonably large.");
                ms.Write(buffer, 0, read);
            }
            json = ms.ToArray();
        }
        catch (InvalidDataException) { throw; }
        catch (Exception ex) when (ex is InvalidOperationException or IOException)
        {
            throw new InvalidDataException("Not a readable ListPad backup file.", ex);
        }

        int schema;
        try
        {
            using var doc = JsonDocument.Parse(json);
            if (!doc.RootElement.TryGetProperty("schemaVersion", out var v) || !v.TryGetInt32(out schema))
                throw new InvalidDataException("Not a ListPad backup: the schema version is missing.");
        }
        catch (JsonException ex) { throw new InvalidDataException("Not a readable ListPad backup file.", ex); }
        if (schema < 1 || schema > CurrentSchemaVersion)
            throw new InvalidDataException($"Unsupported backup schema_version {schema}. This ListPad reads versions 1 to {CurrentSchemaVersion}.");

        BackupSnapshot snapshot;
        if (schema <= 2)
        {
            BackupV2.Snapshot? v2;
            try { v2 = JsonSerializer.Deserialize<BackupV2.Snapshot>(json, JsonOptions); }
            catch (JsonException ex) { throw new InvalidDataException("Not a readable ListPad backup file.", ex); }
            if (v2 == null) throw new InvalidDataException("Not a ListPad backup: the snapshot is empty.");
            // Integrity first, in the frozen representation, before mapping.
            if (schema >= 2)
            {
                if (string.IsNullOrWhiteSpace(v2.Checksum)) throw new InvalidDataException("Backup integrity check failed: the checksum is missing. The file was not restored.");
                if (!V2ChecksumMatches(v2))
                    throw new InvalidDataException("Backup integrity check failed: the checksum does not match the content. The file may be corrupt. It was not restored.");
            }
            snapshot = BackupV2.ToCurrent(v2);
        }
        else
        {
            BackupSnapshot? current;
            try { current = JsonSerializer.Deserialize<BackupSnapshot>(json, JsonOptions); }
            catch (JsonException ex) { throw new InvalidDataException("Not a readable ListPad backup file.", ex); }
            if (current == null) throw new InvalidDataException("Not a ListPad backup: the snapshot is empty.");
            if (schema >= 3)
            {
                if (string.IsNullOrWhiteSpace(current.Checksum)) throw new InvalidDataException("Backup integrity check failed: the checksum is missing. The file was not restored.");
                if (!string.Equals(ComputeChecksum(current), current.Checksum, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Backup integrity check failed: the checksum does not match the content. The file may be corrupt. It was not restored.");
            }
            snapshot = current;
        }
        ValidateShape(snapshot);
        return snapshot;
    }

    private static void ValidateShape(BackupSnapshot snapshot)
    {
        if (!string.Equals(snapshot.App, "ListPad", StringComparison.Ordinal)) throw new InvalidDataException("Not a ListPad backup: wrong app marker.");
        if (snapshot.Categories == null || snapshot.Lists == null) throw new InvalidDataException("Not a ListPad backup: categories or lists are missing.");
        if (snapshot.Templates == null) snapshot.Templates = new List<ListTemplate>();
        if (snapshot.SavedViews == null) snapshot.SavedViews = new List<SavedView>();
        if (snapshot.SavedViews.Any(v => v == null || v.Name == null)) throw new InvalidDataException("Not a ListPad backup: a saved view is malformed.");
        if (snapshot.Categories.Any(c => c == null || c.Name == null)) throw new InvalidDataException("Not a ListPad backup: a category is malformed.");
        if (snapshot.Categories.Select(c => c.Id).Distinct().Count() != snapshot.Categories.Count) throw new InvalidDataException("Not a ListPad backup: duplicate category IDs.");
        if (snapshot.Lists.Any(l => l == null || l.Title == null || l.Items == null || l.Items.Any(i => i == null || i.Text == null))) throw new InvalidDataException("Not a ListPad backup: a list or item is malformed.");
        if (snapshot.Lists.Select(l => l.Id).Distinct().Count() != snapshot.Lists.Count) throw new InvalidDataException("Not a ListPad backup: duplicate list IDs.");
        foreach (var l in snapshot.Lists)
            if (l.Items.Select(i => i.Id).Distinct().Count() != l.Items.Count) throw new InvalidDataException("Not a ListPad backup: duplicate item IDs in a list.");
        if (snapshot.Templates.Any(t => t == null || t.Name == null || t.Items == null)) throw new InvalidDataException("Not a ListPad backup: a template is malformed.");
    }

    /// <summary>SHA-256 (hex) of the current-model snapshot serialized
    /// with the checksum field empty. Used for schema 3+ snapshots.
    /// The indented serializer emits Environment.NewLine, so the text
    /// is normalized to LF before hashing: a schema 3 checksum must be
    /// identical on every machine, not depend on the OS newline.</summary>
    public static string ComputeChecksum(BackupSnapshot snapshot)
    {
        var saved = snapshot.Checksum;
        snapshot.Checksum = null;
        try
        {
            var json = JsonSerializer.Serialize(snapshot, JsonOptions);
            return HashJson(json);
        }
        finally { snapshot.Checksum = saved; }
    }

    /// <summary>The v0.2.1 checksum: SHA-256 over the FROZEN v2 DTO
    /// serialization. Genuine v0.2.x backups verify against this, never
    /// against the live models.</summary>
    internal static string ComputeV2Checksum(BackupV2.Snapshot snapshot)
    {
        var saved = snapshot.Checksum;
        snapshot.Checksum = null;
        try
        {
            var json = JsonSerializer.Serialize(snapshot, JsonOptions);
            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(json)));
        }
        finally { snapshot.Checksum = saved; }
    }

    /// <summary>True when the stored v2 checksum matches the frozen
    /// serialization under EITHER newline convention. v0.2.x hashed the
    /// indented JSON exactly as the serializer emitted it, and the
    /// indented writer uses Environment.NewLine: a backup written by
    /// the Windows app carries the CRLF hash, while the committed test
    /// fixtures were generated on Linux and carry the LF hash. Both
    /// are genuine v2 checksums; anything else is corruption.</summary>
    internal static bool V2ChecksumMatches(BackupV2.Snapshot snapshot)
    {
        var stored = snapshot.Checksum;
        if (string.IsNullOrWhiteSpace(stored)) return false;
        var saved = snapshot.Checksum;
        snapshot.Checksum = null;
        try
        {
            var json = JsonSerializer.Serialize(snapshot, JsonOptions);
            var lf = json.Replace("\r\n", "\n");
            return string.Equals(HashJson(lf), stored, StringComparison.OrdinalIgnoreCase)
                || string.Equals(Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(lf.Replace("\n", "\r\n")))), stored, StringComparison.OrdinalIgnoreCase);
        }
        finally { snapshot.Checksum = saved; }
    }

    private static string HashJson(string json) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(json.Replace("\r\n", "\n"))));
}


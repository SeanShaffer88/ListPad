using System.IO.Compression;
using System.Text.Json;
using ListPad.Core.Models;
namespace ListPad.Core.Services;

/// <summary>
/// The JSON document inside a ListPad backup ZIP. Format (schema_version 1):
/// <c>app</c> is always "ListPad", <c>exportedAtUtc</c> is the export time,
/// and <c>categories</c>, <c>lists</c> (each with its <c>items</c>), and
/// <c>settings</c> carry the full app state.
/// </summary>
public sealed class BackupSnapshot
{
    public string App { get; set; } = "ListPad";
    public int SchemaVersion { get; set; } = BackupService.CurrentSchemaVersion;
    public DateTime ExportedAtUtc { get; set; }
    public List<Category> Categories { get; set; } = new();
    public List<PadList> Lists { get; set; } = new();
    public AppSettings? Settings { get; set; }
}

/// <summary>
/// Backup / restore as a single ZIP holding one JSON snapshot
/// (<see cref="EntryName"/>). Restore is replace-all, like Leafpad's, and is
/// validate-first: the ZIP is opened, parsed, and checked completely before
/// any existing data is touched, so a bad backup fails cleanly and leaves
/// the current database alone.
/// </summary>
public sealed class BackupService
{
    public const int CurrentSchemaVersion = 1;
    public const string EntryName = "backup.json";
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    private readonly IDataService _data;
    public BackupService(IDataService data) => _data = data;

    public async Task ExportAsync(string zipPath, AppSettings? settings = null)
    {
        var snapshot = new BackupSnapshot
        {
            ExportedAtUtc = DateTime.UtcNow,
            Categories = (await _data.GetCategoriesAsync()).ToList(),
            Lists = (await _data.GetListsAsync(true)).ToList(),
            Settings = settings,
        };
        var dir = Path.GetDirectoryName(Path.GetFullPath(zipPath));
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
        if (File.Exists(zipPath)) File.Delete(zipPath);
        await using var stream = File.Create(zipPath);
        using var archive = new ZipArchive(stream, ZipArchiveMode.Create);
        var entry = archive.CreateEntry(EntryName, CompressionLevel.Optimal);
        await using var entryStream = entry.Open();
        await JsonSerializer.SerializeAsync(entryStream, snapshot, JsonOptions);
    }

    /// <summary>Imports a backup, replacing all current lists and categories.
    /// Returns the settings stored in the backup, if any. Throws
    /// <see cref="InvalidDataException"/> for any malformed or foreign file,
    /// before any data is changed.</summary>
    public async Task<AppSettings?> ImportAsync(string zipPath)
    {
        var snapshot = ReadAndValidate(zipPath);
        // Validation is complete; only now is existing data replaced.
        foreach (var l in await _data.GetListsAsync(true)) await _data.DeleteListAsync(l.Id);
        foreach (var c in await _data.GetCategoriesAsync()) await _data.DeleteCategoryAsync(c.Id);
        var categoryIds = new Dictionary<int, int>();
        foreach (var c in snapshot.Categories)
        {
            var oldId = c.Id; c.Id = 0;
            await _data.SaveCategoryAsync(c);
            categoryIds[oldId] = c.Id;
        }
        foreach (var l in snapshot.Lists)
        {
            var items = l.Items;
            l.Id = 0;
            l.CategoryId = l.CategoryId.HasValue && categoryIds.TryGetValue(l.CategoryId.Value, out var mapped) ? mapped : null;
            l.Items = new List<ListItem>();
            await _data.SaveListAsync(l);
            foreach (var item in items.OrderBy(i => i.SortOrder))
            {
                item.Id = 0; item.ListId = l.Id;
                await _data.SaveItemAsync(item);
            }
            l.Items = items;
        }
        return snapshot.Settings;
    }

    private static BackupSnapshot ReadAndValidate(string zipPath)
    {
        if (!File.Exists(zipPath)) throw new FileNotFoundException("Backup file not found.", zipPath);
        BackupSnapshot? snapshot;
        try
        {
            using var archive = ZipFile.OpenRead(zipPath);
            var entry = archive.GetEntry(EntryName)
                ?? throw new InvalidDataException($"Not a ListPad backup: '{EntryName}' is missing from the ZIP.");
            using var stream = entry.Open();
            snapshot = JsonSerializer.Deserialize<BackupSnapshot>(stream, JsonOptions);
        }
        catch (InvalidDataException) { throw; }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or IOException)
        {
            throw new InvalidDataException("Not a readable ListPad backup file.", ex);
        }
        if (snapshot == null) throw new InvalidDataException("Not a ListPad backup: the snapshot is empty.");
        if (!string.Equals(snapshot.App, "ListPad", StringComparison.Ordinal)) throw new InvalidDataException("Not a ListPad backup: wrong app marker.");
        if (snapshot.SchemaVersion < 1 || snapshot.SchemaVersion > CurrentSchemaVersion) throw new InvalidDataException($"Unsupported backup schema_version {snapshot.SchemaVersion}.");
        if (snapshot.Categories == null || snapshot.Lists == null) throw new InvalidDataException("Not a ListPad backup: categories or lists are missing.");
        if (snapshot.Lists.Any(l => l == null || l.Items == null)) throw new InvalidDataException("Not a ListPad backup: a list is malformed.");
        return snapshot;
    }
}

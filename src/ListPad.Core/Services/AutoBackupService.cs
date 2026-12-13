using ListPad.Core.Models;
namespace ListPad.Core.Services;

/// <summary>
/// Automatic daily backup (v0.2.0). Off by default. When the user turns it
/// on and picks a folder, the first run of each day writes one full ZIP
/// backup named <c>listpad-backup-yyyyMMdd.zip</c> to that folder. History
/// is bounded: only the newest <see cref="MaxHistory"/> auto backups are
/// kept; older ones are deleted. Manual backups are never pruned (the
/// prune step only touches files that match the auto-backup name pattern).
/// </summary>
public sealed class AutoBackupService
{
    public const int MaxHistory = 7;
    public const string FilePrefix = "listpad-backup-";
    private readonly BackupService _backup;
    public AutoBackupService(IDataService data) => _backup = new BackupService(data);

    public static bool IsDue(AppSettings settings, DateTime nowUtc) =>
        settings.AutoBackupEnabled
        && !string.IsNullOrWhiteSpace(settings.AutoBackupFolder)
        && (settings.AutoBackupLastUtc == null || settings.AutoBackupLastUtc.Value.Date < nowUtc.Date);

    public static string FileNameFor(DateTime dayUtc) => $"{FilePrefix}{dayUtc:yyyyMMdd}.zip";

    /// <summary>Runs the backup when due. Returns the written path, or null
    /// when not due. Updates <see cref="AppSettings.AutoBackupLastUtc"/> on
    /// success; the caller persists the settings.</summary>
    public async Task<string?> RunIfDueAsync(AppSettings settings, DateTime nowUtc)
    {
        if (!IsDue(settings, nowUtc)) return null;
        var folder = settings.AutoBackupFolder!;
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, FileNameFor(nowUtc));
        await _backup.ExportAsync(path, settings);
        settings.AutoBackupLastUtc = nowUtc;
        Prune(folder);
        return path;
    }

    public static void Prune(string folder, int maxHistory = MaxHistory)
    {
        if (!Directory.Exists(folder)) return;
        var files = Directory.GetFiles(folder, FilePrefix + "*.zip")
            .OrderByDescending(f => f, StringComparer.Ordinal)
            .ToList();
        foreach (var old in files.Skip(maxHistory))
        {
            try { File.Delete(old); } catch { /* A locked file stays; the next run retries. */ }
        }
    }
}

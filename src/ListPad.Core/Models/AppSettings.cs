using System.Text.Json;
namespace ListPad.Core.Models;
public class AppSettings
{
    public int SchemaVersion { get; set; } = 2;
    public bool IsGridView { get; set; }
    public bool ShowHidden { get; set; }
    /// <summary>Theme name: "CharcoalCrimson" (default), "Light", or
    /// "HighContrast". The shell maps the name to a theme dictionary.</summary>
    public string Theme { get; set; } = "CharcoalCrimson";
    /// <summary>Automatic daily backup (v0.2.0). Off by default. When on and
    /// a folder is set, one ZIP backup is written per day to that folder and
    /// old auto backups are pruned to <see cref="Services.AutoBackupService.MaxHistory"/> files.</summary>
    public bool AutoBackupEnabled { get; set; }
    public string? AutoBackupFolder { get; set; }
    public DateTime? AutoBackupLastUtc { get; set; }
    public int? SelectedCategoryId { get; set; }
    public string SmartFilter { get; set; } = "All";
    public static string ResolveDataDirectory(string baseDir)
    {
        if (File.Exists(Path.Combine(baseDir, "portable.txt")))
        {
            // PortableApps.com layout: <root>\App\ListPad — the PAF Data
            // folder is <root>\Data, shared with the platform.
            var parent = Directory.GetParent(baseDir);
            if (parent != null && string.Equals(parent.Name, "App", StringComparison.OrdinalIgnoreCase) && parent.Parent != null)
                return Path.Combine(parent.Parent.FullName, "Data");
            // Plain portable folder: data sits next to the exe.
            return Path.Combine(baseDir, "Data");
        }
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ListPad");
    }
    public static string DataDirectory() => ResolveDataDirectory(AppContext.BaseDirectory);
    public static string DefaultPath() => Path.Combine(DataDirectory(), "settings.json");
    public static string DefaultDbPath() => Path.Combine(DataDirectory(), "listpad.db");
    public static AppSettings Load(string path)
    {
        try { if (File.Exists(path)) { var s = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(path)); if (s != null) { if (s.SchemaVersion < 1) s.SchemaVersion = 1; return s; } } } catch { }
        return new AppSettings();
    }
    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(this, new JsonSerializerOptions{WriteIndented=true}));
        File.Move(tmp, path, true);
    }
}

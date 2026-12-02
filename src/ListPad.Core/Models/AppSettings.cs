using System.Text.Json;
namespace ListPad.Core.Models;
public class AppSettings
{
    public int SchemaVersion { get; set; } = 1;
    public bool IsGridView { get; set; }
    public int? SelectedCategoryId { get; set; }
    public string SmartFilter { get; set; } = "All";
    public static string DefaultPath() => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ListPad", "settings.json");
    public static string DefaultDbPath() => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ListPad", "listpad.db");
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

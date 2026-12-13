using System.IO; using System.Windows; using ListPad.Core.Models; using ListPad.Core.Services;
namespace ListPad;
public partial class App : Application
{
    public static SqliteDataService DataService { get; private set; } = null!;
    public static AppSettings Settings { get; private set; } = new();

    /// <summary>Maps a persisted theme name to its dictionary file. All
    /// theme files define the same token keys, so swapping the merged
    /// dictionary re-themes every view (views bind with DynamicResource).</summary>
    public static string ThemeFileFor(string? theme) => theme switch
    {
        "Light" => "Themes/ThemeLight.xaml",
        "HighContrast" => "Themes/ThemeHighContrast.xaml",
        _ => "Themes/ThemeCharcoalCrimson.xaml",
    };

    public static void ApplyTheme(string? theme)
    {
        var app = Current;
        if (app == null) return;
        var dict = new ResourceDictionary { Source = new Uri(ThemeFileFor(theme), UriKind.Relative) };
        app.Resources.MergedDictionaries.Clear();
        app.Resources.MergedDictionaries.Add(dict);
        if (Settings != null) Settings.Theme = theme switch { "Light" => "Light", "HighContrast" => "HighContrast", _ => "CharcoalCrimson" };
    }

    /// <summary>Staged startup log (run.log next to the data). One line per
    /// startup step, so a failed launch names the step that failed. The app
    /// stores no secrets, so nothing needs redaction here.</summary>
    public static void LogStartup(string step)
    {
        try
        {
            var dir = AppSettings.DataDirectory();
            Directory.CreateDirectory(dir);
            File.AppendAllText(Path.Combine(dir, "run.log"), $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} startup: {step}\n");
        }
        catch { }
    }

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        // Show the main window first and own shutdown by it (startup smoke
        // gate rule): no setup or welcome window ever precedes it.
        ShutdownMode = ShutdownMode.OnMainWindowClose;
        LogStartup("settings load start");
        Settings = AppSettings.Load(AppSettings.DefaultPath());
        LogStartup("settings load done");
        ApplyTheme(Settings.Theme);
        LogStartup("theme applied: " + Settings.Theme);
        DataService = new SqliteDataService(AppSettings.DefaultDbPath());
        await DataService.InitializeAsync();
        LogStartup("database ready");
        var window = new Views.MainWindow();
        MainWindow = window;
        window.Show();
        LogStartup("main window shown");
    }
    protected override void OnExit(ExitEventArgs e){ try{ Settings.Save(AppSettings.DefaultPath()); }catch{} base.OnExit(e); }
}

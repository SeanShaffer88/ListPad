using System.IO; using System.Windows; using ListPad.Core.Models; using ListPad.Core.Services;
namespace ListPad;
public partial class App : Application
{
    public static SqliteDataService DataService { get; private set; } = null!;
    public static AppSettings Settings { get; private set; } = new();
    protected override async void OnStartup(StartupEventArgs e){ base.OnStartup(e); DataService=new SqliteDataService(AppSettings.DefaultDbPath()); await DataService.InitializeAsync(); Settings=AppSettings.Load(AppSettings.DefaultPath()); }
    protected override void OnExit(ExitEventArgs e){ try{ Settings.Save(AppSettings.DefaultPath()); }catch{} base.OnExit(e); }
}

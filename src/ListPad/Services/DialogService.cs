using System.Windows; using Microsoft.Win32; using ListPad.Core.Models;
namespace ListPad.Services;
public static class DialogService
{
    public static bool Confirm(string message, string title="Confirm") => MessageBox.Show(message, title, MessageBoxButton.YesNo, MessageBoxImage.Question)==MessageBoxResult.Yes;
    public static Category? PromptCategory(Window owner){ var dlg=new Views.CategoryDialog{Owner=owner}; return dlg.ShowDialog()==true ? dlg.Result : null; }
    public static string? PickExportFile(){ var d=new SaveFileDialog{Filter="SQLite database (*.db)|*.db", FileName="listpad.db"}; return d.ShowDialog()==true?d.FileName:null; }
    public static string? PickImportFile(){ var d=new OpenFileDialog{Filter="SQLite database (*.db)|*.db"}; return d.ShowDialog()==true?d.FileName:null; }
    public static string? PickBackupFile(){ var d=new SaveFileDialog{Filter="ZIP backup (*.zip)|*.zip", FileName="listpad-backup.zip"}; return d.ShowDialog()==true?d.FileName:null; }
    public static string? PickRestoreFile(){ var d=new OpenFileDialog{Filter="ZIP backup (*.zip)|*.zip"}; return d.ShowDialog()==true?d.FileName:null; }
    public static string? PickExportListFile(string formatLabel, string extension, string baseName){ var d=new SaveFileDialog{Filter=$"{formatLabel} (*.{extension})|*.{extension}", DefaultExt=extension, FileName=baseName+"."+extension}; return d.ShowDialog()==true?d.FileName:null; }
    public static string? PickImportListFile(){ var d=new OpenFileDialog{Filter="List files (*.md;*.csv)|*.md;*.csv|Markdown (*.md)|*.md|CSV (*.csv)|*.csv"}; return d.ShowDialog()==true?d.FileName:null; }
    public static string? PromptText(Window owner, string title, string label, string initial = ""){ var dlg=new Views.PromptDialog(title, label, initial){Owner=owner}; return dlg.ShowDialog()==true ? dlg.Value : null; }
}

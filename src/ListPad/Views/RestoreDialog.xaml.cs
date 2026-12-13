using System.IO;
using System.Windows;
using ListPad.Core.Services;
namespace ListPad.Views;

public enum RestoreChoice { Cancel, Copy, Replace }

/// <summary>The safe-restore dialog. It is filled from the validated
/// snapshot (date, schema, counts, titles) before the user picks
/// anything; picking Replace only records the choice — the window
/// still asks for a separate confirmation and writes a safety backup
/// before any data changes.</summary>
public partial class RestoreDialog : Window
{
    public RestoreChoice Choice { get; private set; } = RestoreChoice.Cancel;

    public RestoreDialog(string filePath, BackupSnapshot snapshot)
    {
        InitializeComponent();
        FileText.Text = Path.GetFileName(filePath);
        MetaText.Text = $"Backup date: {snapshot.ExportedAtUtc.ToLocalTime():yyyy-MM-dd HH:mm} · Format version: {snapshot.SchemaVersion}";
        var items = snapshot.Lists.Sum(l => l.Items.Count);
        CountsText.Text = $"{snapshot.Lists.Count} lists · {items} items · {snapshot.Categories.Count} categories · {snapshot.Templates.Count} templates · {snapshot.SavedViews.Count} saved views";
        var titles = snapshot.Lists.Take(5).Select(l => l.Title).ToList();
        TitlesText.Text = titles.Count == 0 ? "(no lists)" : string.Join(", ", titles) + (snapshot.Lists.Count > 5 ? $", and {snapshot.Lists.Count - 5} more" : "");
    }

    private void Copy_Click(object s, RoutedEventArgs e) { Choice = RestoreChoice.Copy; DialogResult = true; }
    private void Replace_Click(object s, RoutedEventArgs e) { Choice = RestoreChoice.Replace; DialogResult = true; }
    private void Cancel_Click(object s, RoutedEventArgs e) { Choice = RestoreChoice.Cancel; DialogResult = false; }
}

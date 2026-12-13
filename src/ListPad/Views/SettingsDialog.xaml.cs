using System.Windows; using System.Windows.Controls; using Microsoft.Win32;
namespace ListPad.Views;
public partial class SettingsDialog : Window
{
    public string ThemeName { get; private set; } = "CharcoalCrimson";
    public bool AutoBackupEnabled { get; private set; }
    public string? AutoBackupFolder { get; private set; }
    public SettingsDialog()
    {
        InitializeComponent();
        var s = App.Settings;
        foreach (ComboBoxItem item in ThemeBox.Items)
            if ((string)item.Tag == s.Theme) ThemeBox.SelectedItem = item;
        if (ThemeBox.SelectedItem == null) ThemeBox.SelectedIndex = 0;
        AutoBackupBox.IsChecked = s.AutoBackupEnabled;
        FolderBox.Text = s.AutoBackupFolder ?? "";
        LastBackupText.Text = s.AutoBackupLastUtc.HasValue
            ? "Last automatic backup: " + s.AutoBackupLastUtc.Value.ToLocalTime().ToString("yyyy-MM-dd HH:mm")
            : "No automatic backup has run yet.";
    }
    private void Browse_Click(object s, RoutedEventArgs e)
    {
        var d = new OpenFolderDialog { Title = "Pick the automatic backup folder" };
        if (d.ShowDialog() == true) FolderBox.Text = d.FolderName;
    }
    private void Ok_Click(object s, RoutedEventArgs e)
    {
        ThemeName = (ThemeBox.SelectedItem as ComboBoxItem)?.Tag as string ?? "CharcoalCrimson";
        AutoBackupEnabled = AutoBackupBox.IsChecked == true;
        var folder = FolderBox.Text.Trim();
        AutoBackupFolder = folder.Length == 0 ? null : folder;
        DialogResult = true;
    }
    private void Cancel_Click(object s, RoutedEventArgs e) => DialogResult = false;
}

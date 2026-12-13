using System.Windows; using System.Windows.Controls; using Microsoft.Win32;
namespace ListPad.Views;
public partial class SettingsDialog : Window
{
    public string ThemeName { get; private set; } = "CharcoalCrimson";
    public bool AutoBackupEnabled { get; private set; }
    public string? AutoBackupFolder { get; private set; }
    /// <summary>A Settings → Data action picked in the dialog. The main
    /// window runs it after the dialog closes (file pickers never stack
    /// on top of this dialog).</summary>
    public string? DataAction { get; private set; }
    public SettingsDialog()
    {
        InitializeComponent();
        // Cap the dialog to the monitor work area, never a fixed pixel cap.
        MaxHeight = SystemParameters.WorkArea.Height * 0.92;
        var s = App.Settings;
        foreach (ComboBoxItem item in ThemeBox.Items)
            if ((string)item.Tag == s.Theme) ThemeBox.SelectedItem = item;
        if (ThemeBox.SelectedItem == null) ThemeBox.SelectedIndex = 0;
        AutoBackupBox.IsChecked = s.AutoBackupEnabled;
        UpdateFolderEnabled();
        FolderBox.Text = s.AutoBackupFolder ?? "";
        LastBackupText.Text = s.AutoBackupLastUtc.HasValue
            ? "Last automatic backup: " + s.AutoBackupLastUtc.Value.ToLocalTime().ToString("yyyy-MM-dd HH:mm")
            : "No automatic backup has run yet.";
    }
    // The folder field and Browse act only while the daily backup is on;
    // both are clearly disabled while it is off.
    private void AutoBackupBox_Toggled(object s, RoutedEventArgs e) => UpdateFolderEnabled();
    private void UpdateFolderEnabled()
    {
        var on = AutoBackupBox.IsChecked == true;
        FolderBox.IsEnabled = on;
        BrowseButton.IsEnabled = on;
    }
    private void Browse_Click(object s, RoutedEventArgs e)
    {
        var d = new OpenFolderDialog { Title = "Pick the automatic backup folder" };
        if (d.ShowDialog() == true) FolderBox.Text = d.FolderName;
    }
    private void CaptureSettings()
    {
        ThemeName = (ThemeBox.SelectedItem as ComboBoxItem)?.Tag as string ?? "CharcoalCrimson";
        AutoBackupEnabled = AutoBackupBox.IsChecked == true;
        var folder = FolderBox.Text.Trim();
        AutoBackupFolder = folder.Length == 0 ? null : folder;
    }
    private void Ok_Click(object s, RoutedEventArgs e)
    {
        CaptureSettings();
        DialogResult = true;
    }
    private void Data_Click(object s, RoutedEventArgs e)
    {
        CaptureSettings();
        DataAction = (s as FrameworkElement)?.Tag as string;
        DialogResult = true;
    }
    private void Cancel_Click(object s, RoutedEventArgs e) => DialogResult = false;
}

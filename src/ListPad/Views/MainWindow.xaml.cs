using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using ListPad.Core.Models;
using ListPad.Core.ViewModels;
using ListPad.Services;
namespace ListPad.Views;

/// <summary>
/// The desk window. It owns the view model, the global keys, settings,
/// the Settings → Data actions, and the layout application
/// (DeskLayoutState → column widths, visibility, and the compact rail
/// flyout). The toolbar, rail, shelf, and editor are separate controls;
/// none of them is ever recreated on a layout change, so selection,
/// draft text, focus, and scroll survive.
/// </summary>
public partial class MainWindow : Window
{
    private MainViewModel Vm => (MainViewModel)DataContext;
    // The selection whose TagsText we watch for the sidebar tag refresh.
    // The old code subscribed on every selection change and never
    // detached, so handlers stacked up on previously selected lists.
    private ListViewModel? _watchedList;
    private bool _railInPopup;

    public MainWindow()
    {
        InitializeComponent();
        DataContext = new MainViewModel(App.DataService);
        RailPopup.PlacementTarget = Toolbar;
        RailPopup.Placement = PlacementMode.Bottom;
        Toolbar.SettingsRequested += Settings_Click;
        Vm.CategoryCreationRequested += async () => { var c = DialogService.PromptCategory(this); if (c != null) await Vm.AddCategoryAsync(c); };
        Vm.ItemFocusRequested += (_, itemId) => Editor.FocusItem(itemId);
        StartMidnightTimer();
        Vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(MainViewModel.IsGridView)) { Shelf.ApplyViewMode(); App.Settings.IsGridView = Vm.IsGridView; }
            if (e.PropertyName == nameof(MainViewModel.ShowHidden)) App.Settings.ShowHidden = Vm.ShowHidden;
            if (e.PropertyName == nameof(MainViewModel.IsReadMode) || e.PropertyName == nameof(MainViewModel.SelectedList)) Editor.UpdateDetailMode();
            if (e.PropertyName == nameof(MainViewModel.SelectedList))
            {
                WatchSelectedList(Vm.SelectedList);
                if (Vm.SelectedList != null) Vm.Layout.OnListOpened();
            }
        };
        Vm.Layout.PropertyChanged += (_, _) => ApplyLayout();
        Loaded += async (_, _) =>
        {
            await Vm.LoadAsync();
            Vm.IsGridView = App.Settings.IsGridView;
            Vm.ShowHidden = App.Settings.ShowHidden;
            Shelf.ApplyViewMode();
            ApplyLayout();
            await RunAutoBackupAsync();
        };
        SizeChanged += (_, e) =>
        {
            // Focus moves only on a real mode flip (ApplyLayout runs from
            // the Layout PropertyChanged handler), never on a plain resize.
            Vm.Layout.OnWindowWidthChanged(e.NewSize.Width);
        };
        PreviewKeyDown += OnPreviewKeyDown;
    }

    private void WatchSelectedList(ListViewModel? list)
    {
        if (_watchedList != null) _watchedList.PropertyChanged -= OnWatchedListChanged;
        _watchedList = list;
        if (_watchedList != null) _watchedList.PropertyChanged += OnWatchedListChanged;
    }
    private void OnWatchedListChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs pe)
    {
        if (pe.PropertyName == nameof(ListViewModel.TagsText)) Vm.RefreshTags();
    }

    /// <summary>Applies DeskLayoutState to the desk grid. The rail moves
    /// into the flyout popup in compact mode and back into its column in
    /// wide mode; the control instance (and its scroll state) is kept.</summary>
    private void ApplyLayout()
    {
        var layout = Vm.Layout;
        if (layout.IsCompact && !_railInPopup)
        {
            DeskGrid.Children.Remove(Rail);
            RailPopupHost.Children.Add(Rail);
            _railInPopup = true;
        }
        else if (!layout.IsCompact && _railInPopup)
        {
            RailPopupHost.Children.Remove(Rail);
            Grid.SetColumn(Rail, 0);
            DeskGrid.Children.Add(Rail);
            _railInPopup = false;
            RailPopup.IsOpen = false;
        }
        RailPopup.IsOpen = layout.IsCompact && layout.RailFlyoutOpen;
        RailCol.Width = new GridLength(layout.ShowRail ? 220 : 0);
        ShelfCol.Width = layout.ShowShelf ? (layout.IsCompact ? new GridLength(1, GridUnitType.Star) : new GridLength(360)) : new GridLength(0);
        EditorCol.Width = layout.ShowEditor ? new GridLength(1, GridUnitType.Star) : new GridLength(0);
        Rail.Visibility = layout.ShowRail || _railInPopup ? Visibility.Visible : Visibility.Collapsed;
        Shelf.Visibility = layout.ShowShelf ? Visibility.Visible : Visibility.Collapsed;
        Editor.Visibility = layout.ShowEditor ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Compact Back path: focus returns to the selected card.</summary>
    public void FocusShelf() => Shelf.FocusSelectedCard();

    /// <summary>Opens the paste dialog. The clipboard is read only when
    /// the user presses the button inside the dialog.</summary>
    public async void OpenPasteDialog()
    {
        var dlg = new PasteDialog(Vm.Lists.Select(l => l.Model), Vm.SelectedList?.Id) { Owner = this };
        if (dlg.ShowDialog() != true) return;
        await Vm.PasteChecklistAsync(dlg.PastedText, dlg.TargetListId);
    }

    // Local-midnight refresh for Edited today and Due: a timer set to
    // the next local midnight, re-armed after it fires. Correctness on a
    // real Windows run (sleep/resume) is Unverified.
    private System.Windows.Threading.DispatcherTimer? _midnightTimer;
    private void StartMidnightTimer()
    {
        var now = DateTime.Now;
        var next = now.Date.AddDays(1).AddSeconds(5);
        _midnightTimer = new System.Windows.Threading.DispatcherTimer { Interval = next - now };
        _midnightTimer.Tick += (_, _) => { Vm.RefreshTimeViews(); StartMidnightTimer(); };
        _midnightTimer.Start();
    }

    // Automatic daily backup: silent when it runs; the Settings dialog
    // shows the last run time. A failure is logged, never blocking startup.
    private async Task RunAutoBackupAsync() { try { var path = await new ListPad.Core.Services.AutoBackupService(App.DataService).RunIfDueAsync(App.Settings, DateTime.UtcNow); if (path != null) { App.Settings.Save(AppSettings.DefaultPath()); App.LogStartup("auto backup written: " + System.IO.Path.GetFileName(path)); } } catch (Exception ex) { App.LogStartup("auto backup failed: " + ex.Message); } }

    private async void OnPreviewKeyDown(object s, KeyEventArgs e)
    {
        if (e.Key == Key.F && Keyboard.Modifiers.HasFlag(ModifierKeys.Control)) { Toolbar.FocusSearch(); e.Handled = true; }
        if (Keyboard.Modifiers.HasFlag(ModifierKeys.Control) && (e.Key == Key.Up || e.Key == Key.Down) && Editor.ItemsControl.SelectedItem is ListItemViewModel item && Vm.SelectedList != null) { await Vm.MoveSelectedItemAsync(item, e.Key == Key.Up ? -1 : 1); Editor.ItemsControl.SelectedItem = item; e.Handled = true; }
        if (e.Key == Key.Delete && Vm.SelectedList != null && FocusIsInCardShelf()) { if (DialogService.Confirm("Delete selected list?")) _ = Vm.DeleteSelectedAsync(); e.Handled = true; }
        // Ctrl+Z is Undo for destructive actions ONLY when focus is not
        // in a text editor: inside a text box, combo box, date picker,
        // or rich text box the key keeps its native text-undo meaning.
        if (e.Key == Key.Z && Keyboard.Modifiers.HasFlag(ModifierKeys.Control) && !Keyboard.Modifiers.HasFlag(ModifierKeys.Shift) && !FocusIsInTextEditor()) { await Vm.UndoAsync(); e.Handled = true; }
    }

    private bool FocusIsInTextEditor()
    {
        var el = Keyboard.FocusedElement as DependencyObject;
        while (el != null)
        {
            if (el is TextBox || el is ComboBox || el is DatePicker || el is PasswordBox || el is RichTextBox) return true;
            el = System.Windows.Media.VisualTreeHelper.GetParent(el) ?? (el as FrameworkElement)?.Parent;
        }
        return false;
    }

    // Delete may act on a list only when focus sits inside the card shelf
    // (the ListsBox) and NOT inside any editor: a text box, combo box,
    // date picker, password box, or rich text box anywhere in the focus
    // chain wins, and the key keeps its normal editing meaning there.
    private bool FocusIsInCardShelf()
    {
        var el = Keyboard.FocusedElement as DependencyObject;
        var inShelf = false;
        while (el != null)
        {
            if (el is TextBox || el is ComboBox || el is DatePicker || el is PasswordBox || el is RichTextBox)
                return false;
            if (el == Shelf.ListsControl) inShelf = true;
            el = System.Windows.Media.VisualTreeHelper.GetParent(el) ?? (el as FrameworkElement)?.Parent;
        }
        return inShelf;
    }

    private void Settings_Click()
    {
        var dlg = new SettingsDialog { Owner = this };
        if (dlg.ShowDialog() != true) return;
        App.Settings.Theme = dlg.ThemeName;
        App.ApplyTheme(dlg.ThemeName);
        App.Settings.AutoBackupEnabled = dlg.AutoBackupEnabled;
        App.Settings.AutoBackupFolder = dlg.AutoBackupFolder;
        App.Settings.Save(AppSettings.DefaultPath());
        _ = RunAutoBackupAsync();
        if (dlg.DataAction != null) _ = RunDataActionAsync(dlg.DataAction);
    }

    // ---- Settings → Data actions (moved out of the rail) ----
    private async Task RunDataActionAsync(string action)
    {
        switch (action)
        {
            case "ExportDb":
                { var f = DialogService.PickExportFile(); if (f != null) await App.DataService.ExportAsync(f); }
                break;
            case "ImportDb":
                {
                    var f = DialogService.PickImportFile(); if (f == null) return;
                    if (!DialogService.Confirm("Import will replace the current database. Continue?")) return;
                    try { await App.DataService.ImportAsync(f); await Vm.LoadAsync(); }
                    catch (Exception ex) { MessageBox.Show("Import failed: " + ex.Message); }
                }
                break;
            case "Backup":
                {
                    var f = DialogService.PickBackupFile(); if (f == null) return;
                    try { await new ListPad.Core.Services.BackupService(App.DataService).ExportAsync(f, App.Settings); MessageBox.Show("Backup written to " + f); }
                    catch (Exception ex) { MessageBox.Show("Backup failed: " + ex.Message); }
                }
                break;
            case "Restore":
                {
                    var f = DialogService.PickRestoreFile(); if (f == null) return;
                    var backup = new ListPad.Core.Services.BackupService(App.DataService);
                    ListPad.Core.Services.BackupSnapshot snapshot;
                    try { snapshot = backup.ReadAndValidate(f); }
                    catch (Exception ex) { MessageBox.Show("That file is not a usable ListPad backup: " + ex.Message); return; }
                    var dlg = new RestoreDialog(f, snapshot) { Owner = this };
                    if (dlg.ShowDialog() != true) return;
                    try
                    {
                        if (dlg.Choice == RestoreChoice.Copy)
                        {
                            var report = await App.DataService.ImportSnapshotAsCopyAsync(snapshot);
                            await Vm.LoadAsync();
                            Vm.StatusMessage = "Restore as a copy finished." + (report.HasNotes ? " " + string.Join(" ", report.Notes) : "");
                            if (report.HasNotes) MessageBox.Show(string.Join("\n", report.Notes), "Restore notes");
                        }
                        else if (dlg.Choice == RestoreChoice.Replace)
                        {
                            if (!DialogService.Confirm("Replace EVERYTHING? Your current lists are removed and the backup takes their place. A safety backup of the current data is written first.")) return;
                            // Safety backup of the CURRENT data, written
                            // and verified before anything is replaced.
                            var dir = System.IO.Path.GetDirectoryName(App.DataService.DbPath) ?? ".";
                            var safety = System.IO.Path.Combine(dir, $"pre-restore-{DateTime.Now:yyyyMMdd-HHmmss}.zip");
                            await backup.ExportAsync(safety, App.Settings);
                            var report = await App.DataService.ReplaceAllAsync(snapshot);
                            await Vm.LoadAsync();
                            // This machine's settings stay: theme,
                            // auto-backup switch and folder are never
                            // adopted from a backup file.
                            Vm.StatusMessage = $"Replace finished. Safety backup of the old data: {System.IO.Path.GetFileName(safety)}." + (report.HasNotes ? " " + string.Join(" ", report.Notes) : "");
                            if (report.HasNotes) MessageBox.Show(string.Join("\n", report.Notes), "Restore notes");
                        }
                    }
                    catch (Exception ex) { MessageBox.Show("Restore failed: " + ex.Message); }
                }
                break;
            case "ImportList":
                {
                    var f = DialogService.PickImportListFile(); if (f == null) return;
                    try { var list = await new ListPad.Core.Services.ListTransferService(App.DataService).ImportListAsync(f); await Vm.LoadAsync(); Vm.SelectedList = Vm.Lists.FirstOrDefault(x => x.Id == list.Id); MessageBox.Show("List imported: " + list.Title); }
                    catch (Exception ex) { MessageBox.Show("Import failed: " + ex.Message); }
                }
                break;
        }
    }
}

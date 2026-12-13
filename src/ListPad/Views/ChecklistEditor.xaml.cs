using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ListPad.Core.Models;
using ListPad.Core.ViewModels;
using ListPad.Services;
namespace ListPad.Views;

/// <summary>The checklist editor. It owns read-mode rendering, item
/// drag-and-drop, and the per-list actions (archive, hide, template,
/// export). The window owns global keys and settings.</summary>
public partial class ChecklistEditor : UserControl
{
    private Point _dragStart;
    public ChecklistEditor() { InitializeComponent(); }
    private MainViewModel Vm => (MainViewModel)DataContext;
    public ListBox ItemsControl => ItemsBox;

    /// <summary>Moves focus to the item list (compact navigation and
    /// Ctrl+Up/Down handling in the window use this).</summary>
    public void FocusItems() { ItemsBox.Focus(); }

    // Read/Edit swap: read mode renders the selected list's items
    // formatted and read-only; edit mode is the item list.
    public void UpdateDetailMode()
    {
        var read = Vm.IsReadMode && Vm.SelectedList != null;
        ReadBox.Visibility = read ? Visibility.Visible : Visibility.Collapsed;
        ItemsBox.Visibility = read ? Visibility.Collapsed : Visibility.Visible;
        AddItemPanel.Visibility = read ? Visibility.Collapsed : Visibility.Visible;
        if (read) RenderReadMode();
    }
    private void RenderReadMode()
    {
        var doc = new System.Windows.Documents.FlowDocument { FontFamily = new System.Windows.Media.FontFamily("Segoe UI"), Foreground = TryFindResource("PrimaryTextBrush") as System.Windows.Media.Brush };
        if (Vm.SelectedList != null) foreach (var item in Vm.SelectedList.Items) foreach (var line in ListPad.Core.Services.TextFormatter.Format(item.Text)) doc.Blocks.Add(ToParagraph(line));
        ReadBox.Document = doc;
    }
    private static System.Windows.Documents.Paragraph ToParagraph(ListPad.Core.Services.FormattedLine line)
    {
        var p = new System.Windows.Documents.Paragraph();
        if (line.HeadingLevel > 0) { p.FontSize = line.HeadingLevel == 1 ? 20 : line.HeadingLevel == 2 ? 17 : 15; p.FontWeight = FontWeights.SemiBold; p.Margin = new Thickness(0, 8, 0, 2); }
        else { p.FontSize = 13; p.Margin = new Thickness(line.IsBullet ? 14 : 0, 1, 0, 1); if (line.IsBullet) p.Inlines.Add(new System.Windows.Documents.Run("•  ")); }
        foreach (var run in line.Runs) { var r = new System.Windows.Documents.Run(run.Text); if (run.Bold) r.FontWeight = FontWeights.Bold; if (run.Italic) r.FontStyle = FontStyles.Italic; if (run.Underline) r.TextDecorations = TextDecorations.Underline; p.Inlines.Add(r); }
        if (p.Inlines.Count == 0) p.Inlines.Add(new System.Windows.Documents.Run(""));
        return p;
    }

    private async void NewRun_Click(object s, RoutedEventArgs e)
    {
        if (Vm.SelectedList == null) return;
        var owner = Window.GetWindow(this);
        if (owner == null) return;
        var dlg = new NewRunDialog(Vm.SelectedList.Title) { Owner = owner };
        if (dlg.ShowDialog() != true) return;
        await Vm.StartNewRunAsync(dlg.CarryDueDates);
    }

    private void Paste_Click(object s, RoutedEventArgs e)
    {
        if (Window.GetWindow(this) is MainWindow w) w.OpenPasteDialog();
    }

    /// <summary>Item text saves on commit: focus leave is one edit, no
    /// matter how many keystrokes it held.</summary>
    private async void ItemText_LostFocus(object s, RoutedEventArgs e)
    {
        if ((s as FrameworkElement)?.DataContext is ListItemViewModel item && Vm.SelectedList != null)
            await Vm.SelectedList.CommitItemTextAsync(item);
    }

    /// <summary>Scrolls to one item and focuses its text box (search and
    /// Due rows open the exact item). Virtualization can delay the
    /// container; one dispatcher retry covers the common case, and the
    /// list itself keeps focus otherwise.</summary>
    public void FocusItem(int? itemId)
    {
        if (itemId == null) { FocusItems(); return; }
        var item = Vm.SelectedList?.Items.FirstOrDefault(i => i.Id == itemId.Value);
        if (item == null) { FocusItems(); return; }
        ItemsBox.ScrollIntoView(item);
        Dispatcher.BeginInvoke(new Action(() =>
        {
            var container = ItemsBox.ItemContainerGenerator.ContainerFromItem(item) as ListBoxItem;
            if (container == null) { FocusItems(); return; }
            container.Focus();
            var box = FindTextBox(container);
            box?.Focus();
            box?.CaretIndex = box.Text.Length;
        }), System.Windows.Threading.DispatcherPriority.Loaded);
    }
    private static TextBox? FindTextBox(DependencyObject root)
    {
        for (var i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(root, i);
            if (child is TextBox tb && tb.GetBindingExpression(TextBox.TextProperty)?.ParentBinding.Path.Path == "Text") return tb;
            var found = FindTextBox(child);
            if (found != null) return found;
        }
        return null;
    }

    private void OpenLinked_Click(object s, RoutedEventArgs e)
    {
        if ((s as FrameworkElement)?.DataContext is ListItemViewModel item) Vm.OpenLinked(item);
    }
    private async void Unlink_Click(object s, RoutedEventArgs e)
    {
        if ((s as FrameworkElement)?.DataContext is ListItemViewModel item) await Vm.UnlinkItemAsync(item);
    }
    private async void Link_Click(object s, RoutedEventArgs e)
    {
        if ((s as FrameworkElement)?.DataContext is not ListItemViewModel item) return;
        var owner = Window.GetWindow(this);
        if (owner == null) return;
        // Candidates: every list but the item's own (self-links are
        // rejected in Core as well). Hidden lists stay out unless the
        // user shows hidden lists.
        var candidates = Vm.Lists.Where(l => l.Id != Vm.SelectedList?.Id && (Vm.ShowHidden || !l.IsHidden)).ToList();
        var dlg = new LinkDialog(candidates) { Owner = owner };
        if (dlg.ShowDialog() != true) return;
        if (dlg.CreateNew) await Vm.TurnIntoChecklistAsync(item);
        else if (dlg.ChosenList != null) await Vm.LinkItemToAsync(item, dlg.ChosenList);
    }

    private void Back_Click(object s, RoutedEventArgs e)
    {
        Vm.Layout.BackToShelf();
        (Window.GetWindow(this) as MainWindow)?.FocusShelf();
    }
    private void AddItem_KeyDown(object s, KeyEventArgs e) { if (e.Key == Key.Enter && Vm.SelectedList != null) _ = Vm.SelectedList.AddItemAsync(); }
    private void Archive_Click(object s, RoutedEventArgs e) => _ = Vm.ArchiveSelectedAsync();
    private void Hide_Click(object s, RoutedEventArgs e) => _ = Vm.HideSelectedAsync();
    private async void SaveTemplate_Click(object s, RoutedEventArgs e)
    {
        if (Vm.SelectedList == null) return;
        var owner = Window.GetWindow(this);
        if (owner == null) return;
        var name = DialogService.PromptText(owner, "Save as Template", "Template name", Vm.SelectedList.Title);
        if (name == null) return;
        await Vm.SaveSelectedAsTemplateAsync(name);
        MessageBox.Show("Template saved: " + name);
    }
    private async Task ExportListAs(string formatLabel, string extension)
    {
        if (Vm.SelectedList == null) return;
        var f = DialogService.PickExportListFile(formatLabel, extension, Vm.SelectedList.Title);
        if (f == null) return;
        try { await new ListPad.Core.Services.ListTransferService(App.DataService).ExportListAsync(Vm.SelectedList.Model, f); MessageBox.Show("List exported to " + f); }
        catch (Exception ex) { MessageBox.Show("Export failed: " + ex.Message); }
    }
    private async void ExportMd_Click(object s, RoutedEventArgs e) => await ExportListAs("Markdown", "md");
    private async void ExportCsv_Click(object s, RoutedEventArgs e) => await ExportListAs("CSV", "csv");
    private async void ExportHtml_Click(object s, RoutedEventArgs e) => await ExportListAs("HTML", "html");

    // Native drag-and-drop (view-only): drag ListItemViewModel, drop
    // reorders via Items.Move + PersistOrder.
    private void Items_PreviewMouseMove(object s, MouseEventArgs e) { if (e.LeftButton == MouseButtonState.Pressed && ItemsBox.SelectedItem != null) { _dragStart = e.GetPosition(null); DragDrop.DoDragDrop(ItemsBox, ItemsBox.SelectedItem, DragDropEffects.Move); } }
    private void Items_DragOver(object s, DragEventArgs e) => e.Effects = DragDropEffects.Move;
    private async void Items_Drop(object s, DragEventArgs e)
    {
        if (Vm.SelectedList == null) return;
        if (!e.Data.GetDataPresent(typeof(ListItemViewModel))) return;
        var dragged = (ListItemViewModel)e.Data.GetData(typeof(ListItemViewModel))!;
        var target = ((FrameworkElement)e.OriginalSource).DataContext as ListItemViewModel;
        if (target == null || target == dragged) return;
        var list = Vm.SelectedList;
        var from = list.Items.IndexOf(dragged);
        var to = list.Items.IndexOf(target);
        list.Items.Move(from, to);
        await list.PersistOrderAsync();
    }
}

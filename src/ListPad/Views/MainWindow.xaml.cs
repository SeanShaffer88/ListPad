
using System.Windows; using System.Windows.Input; using ListPad.Core.Models; using ListPad.Core.ViewModels; using ListPad.Services;
namespace ListPad.Views;
public partial class MainWindow : Window
{
    private MainViewModel Vm => (MainViewModel)DataContext;
    private Point _dragStart;
    // The selection whose TagsText we watch for the sidebar tag refresh.
    // The old code subscribed on every selection change and never
    // detached, so handlers stacked up on previously selected lists.
    private ListViewModel? _watchedList;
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
    public MainWindow(){ InitializeComponent(); DataContext=new MainViewModel(App.DataService); Vm.CategoryCreationRequested+=async()=>{ var c=DialogService.PromptCategory(this); if(c!=null) await Vm.AddCategoryAsync(c); }; Vm.PropertyChanged+=(_,e)=>{ if(e.PropertyName==nameof(MainViewModel.IsGridView)){ ApplyViewMode(); App.Settings.IsGridView=Vm.IsGridView; } if(e.PropertyName==nameof(MainViewModel.ShowHidden)) App.Settings.ShowHidden=Vm.ShowHidden; if(e.PropertyName==nameof(MainViewModel.IsReadMode)||e.PropertyName==nameof(MainViewModel.SelectedList)) UpdateDetailMode(); if(e.PropertyName==nameof(MainViewModel.SelectedList)) WatchSelectedList(Vm.SelectedList); }; Loaded+=async(_,_)=>{ await Vm.LoadAsync(); Vm.IsGridView=App.Settings.IsGridView; Vm.ShowHidden=App.Settings.ShowHidden; ApplyViewMode(); await RunAutoBackupAsync(); }; PreviewKeyDown+=OnPreviewKeyDown; }
    // Automatic daily backup: silent when it runs; the Settings dialog
    // shows the last run time. A failure is logged, never blocking startup.
    private async Task RunAutoBackupAsync(){ try{ var path=await new ListPad.Core.Services.AutoBackupService(App.DataService).RunIfDueAsync(App.Settings, DateTime.UtcNow); if(path!=null){ App.Settings.Save(AppSettings.DefaultPath()); App.LogStartup("auto backup written: "+System.IO.Path.GetFileName(path)); } }catch(Exception ex){ App.LogStartup("auto backup failed: "+ex.Message); } }
    // Read/Edit swap for the detail pane: read mode renders the selected
    // list's items formatted and read-only; edit mode is the item list.
    private void UpdateDetailMode(){ var read=Vm.IsReadMode && Vm.SelectedList!=null; ReadBox.Visibility=read?Visibility.Visible:Visibility.Collapsed; ItemsBox.Visibility=read?Visibility.Collapsed:Visibility.Visible; AddItemPanel.Visibility=read?Visibility.Collapsed:Visibility.Visible; if(read) RenderReadMode(); }
    private void RenderReadMode(){ var doc=new System.Windows.Documents.FlowDocument{ FontFamily=new System.Windows.Media.FontFamily("Segoe UI"), Foreground=TryFindResource("PrimaryTextBrush") as System.Windows.Media.Brush }; if(Vm.SelectedList!=null) foreach(var item in Vm.SelectedList.Items) foreach(var line in ListPad.Core.Services.TextFormatter.Format(item.Text)) doc.Blocks.Add(ToParagraph(line)); ReadBox.Document=doc; }
    private static System.Windows.Documents.Paragraph ToParagraph(ListPad.Core.Services.FormattedLine line){ var p=new System.Windows.Documents.Paragraph(); if(line.HeadingLevel>0){ p.FontSize=line.HeadingLevel==1?20:line.HeadingLevel==2?17:15; p.FontWeight=FontWeights.SemiBold; p.Margin=new Thickness(0,8,0,2); } else { p.FontSize=13; p.Margin=new Thickness(line.IsBullet?14:0,1,0,1); if(line.IsBullet) p.Inlines.Add(new System.Windows.Documents.Run("•  ")); } foreach(var run in line.Runs){ var r=new System.Windows.Documents.Run(run.Text); if(run.Bold) r.FontWeight=FontWeights.Bold; if(run.Italic) r.FontStyle=FontStyles.Italic; if(run.Underline) r.TextDecorations=TextDecorations.Underline; p.Inlines.Add(r); } if(p.Inlines.Count==0) p.Inlines.Add(new System.Windows.Documents.Run("")); return p; }
    // View-only: List view stacks cards full-width; Grid view uses a WrapPanel
    // with a fixed item width so cards land in two columns in the middle pane.
    private void ApplyViewMode(){ if(Vm.IsGridView){ var f=new System.Windows.FrameworkElementFactory(typeof(System.Windows.Controls.WrapPanel)); f.SetValue(System.Windows.Controls.WrapPanel.ItemWidthProperty, 174.0); ListsBox.ItemsPanel=new System.Windows.Controls.ItemsPanelTemplate(f); } else { ListsBox.ItemsPanel=new System.Windows.Controls.ItemsPanelTemplate(new System.Windows.FrameworkElementFactory(typeof(System.Windows.Controls.StackPanel))); } }
    private async void OnPreviewKeyDown(object s, KeyEventArgs e){ if(e.Key==Key.F && Keyboard.Modifiers.HasFlag(ModifierKeys.Control)){ SearchBox.Focus(); SearchBox.SelectAll(); e.Handled=true; } if(Keyboard.Modifiers.HasFlag(ModifierKeys.Control) && (e.Key==Key.Up||e.Key==Key.Down) && ItemsBox.SelectedItem is ListItemViewModel item && Vm.SelectedList!=null){ await Vm.MoveSelectedItemAsync(item, e.Key==Key.Up?-1:1); ItemsBox.SelectedItem=item; e.Handled=true; } if(e.Key==Key.Delete && Vm.SelectedList!=null && FocusIsInCardShelf()){ if(DialogService.Confirm("Delete selected list?")) _=Vm.DeleteSelectedAsync(); e.Handled=true; } }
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
            if (el is System.Windows.Controls.TextBox || el is System.Windows.Controls.ComboBox ||
                el is System.Windows.Controls.DatePicker || el is System.Windows.Controls.PasswordBox ||
                el is System.Windows.Controls.RichTextBox)
                return false;
            if (el == ListsBox) inShelf = true;
            el = System.Windows.Media.VisualTreeHelper.GetParent(el) ?? (el as FrameworkElement)?.Parent;
        }
        return inShelf;
    }
    private void SearchBox_KeyDown(object s, KeyEventArgs e){ if(e.Key==Key.Enter) Vm.ApplyFilter(); }
    private void AddItem_KeyDown(object s, KeyEventArgs e){ if(e.Key==Key.Enter && Vm.SelectedList!=null) _=Vm.SelectedList.AddItemAsync(); }
    private void FilterAll_Click(object s,RoutedEventArgs e)=>Vm.SetFilter("All");
    private void FilterPinned_Click(object s,RoutedEventArgs e)=>Vm.SetFilter("Pinned");
    private void FilterToday_Click(object s,RoutedEventArgs e)=>Vm.SetFilter("Today");
    private void FilterArchived_Click(object s,RoutedEventArgs e)=>Vm.SetFilter("Archived");
    private void Settings_Click(object s,RoutedEventArgs e){ var dlg=new SettingsDialog{Owner=this}; if(dlg.ShowDialog()!=true) return; App.Settings.Theme=dlg.ThemeName; App.ApplyTheme(dlg.ThemeName); App.Settings.AutoBackupEnabled=dlg.AutoBackupEnabled; App.Settings.AutoBackupFolder=dlg.AutoBackupFolder; App.Settings.Save(AppSettings.DefaultPath()); _=RunAutoBackupAsync(); }
    private async void AddCategory_Click(object s,RoutedEventArgs e){ var c=DialogService.PromptCategory(this); if(c==null) return; await App.DataService.SaveCategoryAsync(c); await Vm.LoadAsync(); }
    private async void Export_Click(object s,RoutedEventArgs e){ var f=DialogService.PickExportFile(); if(f!=null) await App.DataService.ExportAsync(f); }
    private async void Import_Click(object s,RoutedEventArgs e){ var f=DialogService.PickImportFile(); if(f==null) return; if(!DialogService.Confirm("Import will replace the current database. Continue?")) return; await App.DataService.ImportAsync(f); await Vm.LoadAsync(); }
    private async void SaveTemplate_Click(object s,RoutedEventArgs e){ if(Vm.SelectedList==null) return; var name=DialogService.PromptText(this,"Save as Template","Template name",Vm.SelectedList.Title); if(name==null) return; await Vm.SaveSelectedAsTemplateAsync(name); MessageBox.Show("Template saved: "+name); }
    private async Task ExportListAs(string formatLabel,string extension){ if(Vm.SelectedList==null) return; var f=DialogService.PickExportListFile(formatLabel,extension,Vm.SelectedList.Title); if(f==null) return; try{ await new ListPad.Core.Services.ListTransferService(App.DataService).ExportListAsync(Vm.SelectedList.Model,f); MessageBox.Show("List exported to "+f); }catch(Exception ex){ MessageBox.Show("Export failed: "+ex.Message); } }
    private async void ExportMd_Click(object s,RoutedEventArgs e)=>await ExportListAs("Markdown","md");
    private async void ExportCsv_Click(object s,RoutedEventArgs e)=>await ExportListAs("CSV","csv");
    private async void ExportHtml_Click(object s,RoutedEventArgs e)=>await ExportListAs("HTML","html");
    private async void ImportList_Click(object s,RoutedEventArgs e){ var f=DialogService.PickImportListFile(); if(f==null) return; try{ var list=await new ListPad.Core.Services.ListTransferService(App.DataService).ImportListAsync(f); await Vm.LoadAsync(); Vm.SelectedList=Vm.Lists.FirstOrDefault(x=>x.Id==list.Id); MessageBox.Show("List imported: "+list.Title); }catch(Exception ex){ MessageBox.Show("Import failed: "+ex.Message); } }
    private void Archive_Click(object s,RoutedEventArgs e)=>_=Vm.ArchiveSelectedAsync();
    private void Hide_Click(object s,RoutedEventArgs e)=>_=Vm.HideSelectedAsync();
    private async void Backup_Click(object s,RoutedEventArgs e){ var f=DialogService.PickBackupFile(); if(f==null) return; try{ await new ListPad.Core.Services.BackupService(App.DataService).ExportAsync(f,App.Settings); MessageBox.Show("Backup written to "+f); }catch(Exception ex){ MessageBox.Show("Backup failed: "+ex.Message); } }
    private async void Restore_Click(object s,RoutedEventArgs e){ var f=DialogService.PickRestoreFile(); if(f==null) return; if(!DialogService.Confirm("Restore replaces ALL current lists and categories with the backup. Continue?")) return; try{ var settings=await new ListPad.Core.Services.BackupService(App.DataService).ImportAsync(f); if(settings!=null){ App.Settings.IsGridView=settings.IsGridView; App.Settings.ShowHidden=settings.ShowHidden; App.Settings.SelectedCategoryId=settings.SelectedCategoryId; App.Settings.SmartFilter=settings.SmartFilter; App.Settings.AutoBackupEnabled=settings.AutoBackupEnabled; App.Settings.AutoBackupFolder=settings.AutoBackupFolder; App.ApplyTheme(settings.Theme); } await Vm.LoadAsync(); Vm.IsGridView=App.Settings.IsGridView; Vm.ShowHidden=App.Settings.ShowHidden; ApplyViewMode(); MessageBox.Show("Restore complete."); }catch(Exception ex){ MessageBox.Show("Restore failed: "+ex.Message); } }
    // Native drag-and-drop (view-only): drag ListItemViewModel, drop reorders via Items.Move + PersistOrder
    private void Items_PreviewMouseMove(object s, MouseEventArgs e){ if(e.LeftButton==MouseButtonState.Pressed && ItemsBox.SelectedItem!=null){ _dragStart=e.GetPosition(null); DragDrop.DoDragDrop(ItemsBox, ItemsBox.SelectedItem, DragDropEffects.Move); } }
    private void Items_DragOver(object s, DragEventArgs e)=>e.Effects=DragDropEffects.Move;
    private async void Items_Drop(object s, DragEventArgs e){ if(Vm.SelectedList==null) return; if(!e.Data.GetDataPresent(typeof(ListItemViewModel))) return; var dragged=(ListItemViewModel)e.Data.GetData(typeof(ListItemViewModel))!; var target=((FrameworkElement)e.OriginalSource).DataContext as ListItemViewModel; if(target==null||target==dragged) return; var list=Vm.SelectedList; var from=list.Items.IndexOf(dragged); var to=list.Items.IndexOf(target); list.Items.Move(from,to); await list.PersistOrderAsync(); }
}


using System.Windows; using System.Windows.Input; using ListPad.Core.Models; using ListPad.Core.ViewModels; using ListPad.Services;
namespace ListPad.Views;
public partial class MainWindow : Window
{
    private MainViewModel Vm => (MainViewModel)DataContext;
    private Point _dragStart;
    public MainWindow(){ InitializeComponent(); DataContext=new MainViewModel(App.DataService); Vm.PropertyChanged+=(_,e)=>{ if(e.PropertyName==nameof(MainViewModel.IsGridView)) ApplyViewMode(); }; Loaded+=async(_,_)=>{ await Vm.LoadAsync(); Vm.IsGridView=App.Settings.IsGridView; ApplyViewMode(); }; PreviewKeyDown+=OnPreviewKeyDown; }
    // View-only: List view stacks cards full-width; Grid view uses a WrapPanel
    // with a fixed item width so cards land in two columns in the middle pane.
    private void ApplyViewMode(){ if(Vm.IsGridView){ var f=new System.Windows.FrameworkElementFactory(typeof(System.Windows.Controls.WrapPanel)); f.SetValue(System.Windows.Controls.WrapPanel.ItemWidthProperty, 174.0); ListsBox.ItemsPanel=new System.Windows.Controls.ItemsPanelTemplate(f); } else { ListsBox.ItemsPanel=new System.Windows.Controls.ItemsPanelTemplate(new System.Windows.FrameworkElementFactory(typeof(System.Windows.Controls.StackPanel))); } }
    private void OnPreviewKeyDown(object s, KeyEventArgs e){ if(e.Key==Key.F && Keyboard.Modifiers.HasFlag(ModifierKeys.Control)){ SearchBox.Focus(); SearchBox.SelectAll(); e.Handled=true; } if(e.Key==Key.Delete && Vm.SelectedList!=null && !SearchBox.IsFocused){ if(DialogService.Confirm("Delete selected list?")) _=Vm.DeleteSelectedAsync(); e.Handled=true; } }
    private void SearchBox_KeyDown(object s, KeyEventArgs e){ if(e.Key==Key.Enter) Vm.ApplyFilter(); }
    private void AddItem_KeyDown(object s, KeyEventArgs e){ if(e.Key==Key.Enter && Vm.SelectedList!=null) _=Vm.SelectedList.AddItemAsync(); }
    private void FilterAll_Click(object s,RoutedEventArgs e)=>Vm.SetFilter("All");
    private void FilterPinned_Click(object s,RoutedEventArgs e)=>Vm.SetFilter("Pinned");
    private void FilterToday_Click(object s,RoutedEventArgs e)=>Vm.SetFilter("Today");
    private void FilterArchived_Click(object s,RoutedEventArgs e)=>Vm.SetFilter("Archived");
    private void Settings_Click(object s,RoutedEventArgs e)=>MessageBox.Show("Settings are saved automatically to settings.json next to the database.");
    private async void AddCategory_Click(object s,RoutedEventArgs e){ var c=DialogService.PromptCategory(this); if(c==null) return; await App.DataService.SaveCategoryAsync(c); await Vm.LoadAsync(); }
    private async void Export_Click(object s,RoutedEventArgs e){ var f=DialogService.PickExportFile(); if(f!=null) await App.DataService.ExportAsync(f); }
    private async void Import_Click(object s,RoutedEventArgs e){ var f=DialogService.PickImportFile(); if(f==null) return; if(!DialogService.Confirm("Import will replace the current database. Continue?")) return; await App.DataService.ImportAsync(f); await Vm.LoadAsync(); }
    private void Archive_Click(object s,RoutedEventArgs e)=>_=Vm.ArchiveSelectedAsync();
    // Native drag-and-drop (view-only): drag ListItemViewModel, drop reorders via Items.Move + PersistOrder
    private void Items_PreviewMouseMove(object s, MouseEventArgs e){ if(e.LeftButton==MouseButtonState.Pressed && ItemsBox.SelectedItem!=null){ _dragStart=e.GetPosition(null); DragDrop.DoDragDrop(ItemsBox, ItemsBox.SelectedItem, DragDropEffects.Move); } }
    private void Items_DragOver(object s, DragEventArgs e)=>e.Effects=DragDropEffects.Move;
    private async void Items_Drop(object s, DragEventArgs e){ if(Vm.SelectedList==null) return; if(!e.Data.GetDataPresent(typeof(ListItemViewModel))) return; var dragged=(ListItemViewModel)e.Data.GetData(typeof(ListItemViewModel))!; var target=((FrameworkElement)e.OriginalSource).DataContext as ListItemViewModel; if(target==null||target==dragged) return; var list=Vm.SelectedList; var from=list.Items.IndexOf(dragged); var to=list.Items.IndexOf(target); list.Items.Move(from,to); await list.PersistOrderAsync(); }
}

using System.Windows;
using System.Windows.Controls;
using ListPad.Core.Models;
using ListPad.Core.ViewModels;
using ListPad.Services;
namespace ListPad.Views;

/// <summary>The navigation rail. Filter buttons drive the same
/// MainViewModel state the old sidebar drove; the category dialog is the
/// shell's, reached through the window that owns this rail.</summary>
public partial class DeskRail : UserControl
{
    public DeskRail() { InitializeComponent(); }
    private MainViewModel Vm => (MainViewModel)DataContext;
    private void FilterAll_Click(object s, RoutedEventArgs e) => Vm.SetFilter("All");
    private void FilterPinned_Click(object s, RoutedEventArgs e) => Vm.SetFilter("Pinned");
    private void FilterToday_Click(object s, RoutedEventArgs e) => Vm.SetFilter("Today");
    private void FilterArchived_Click(object s, RoutedEventArgs e) => Vm.SetFilter("Archived");
    private void ToggleCategories_Click(object s, RoutedEventArgs e) =>
        CategoriesSection.Visibility = CategoriesSection.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
    private void ToggleTags_Click(object s, RoutedEventArgs e) =>
        TagsSection.Visibility = TagsSection.Visibility == Visibility.Visible ? Visibility.Collapsed : Visibility.Visible;
    private void SavedViewApply_Click(object s, RoutedEventArgs e)
    {
        if ((s as FrameworkElement)?.DataContext is SavedView view) Vm.ApplySavedView(view);
    }
    private async void SavedViewPin_Click(object s, RoutedEventArgs e)
    {
        if ((s as FrameworkElement)?.DataContext is SavedView view) await Vm.TogglePinSavedViewAsync(view);
    }
    private async void SavedViewRename_Click(object s, RoutedEventArgs e)
    {
        if ((s as FrameworkElement)?.DataContext is not SavedView view) return;
        var owner = Window.GetWindow(this);
        if (owner == null) return;
        var name = DialogService.PromptText(owner, "Rename view", "View name", view.Name);
        if (!string.IsNullOrWhiteSpace(name)) await Vm.RenameSavedViewAsync(view, name.Trim());
    }
    private async void SavedViewDelete_Click(object s, RoutedEventArgs e)
    {
        if ((s as FrameworkElement)?.DataContext is SavedView view) await Vm.DeleteSavedViewAsync(view);
    }
    private async void SaveView_Click(object s, RoutedEventArgs e)
    {
        var owner = Window.GetWindow(this);
        if (owner == null) return;
        var name = DialogService.PromptText(owner, "Save view", "View name", "");
        if (!string.IsNullOrWhiteSpace(name)) await Vm.SaveCurrentViewAsync(name.Trim());
    }
    private async void AddCategory_Click(object s, RoutedEventArgs e)
    {
        var owner = Window.GetWindow(this);
        if (owner == null) return;
        var c = DialogService.PromptCategory(owner);
        if (c == null) return;
        await App.DataService.SaveCategoryAsync(c);
        await Vm.LoadAsync();
    }
}

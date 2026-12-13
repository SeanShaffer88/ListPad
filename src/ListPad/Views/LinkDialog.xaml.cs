using System.Windows;
using ListPad.Core.ViewModels;
namespace ListPad.Views;

/// <summary>Link target picker. Result is either "create a new
/// checklist from the item" or the chosen existing list view model.</summary>
public partial class LinkDialog : Window
{
    public bool CreateNew { get; private set; }
    public ListViewModel? ChosenList => ListsBox.SelectedItem as ListViewModel;

    public LinkDialog(IEnumerable<ListViewModel> candidates)
    {
        InitializeComponent();
        ListsBox.ItemsSource = candidates.ToList();
    }

    private void New_Click(object s, RoutedEventArgs e) { CreateNew = true; DialogResult = true; }
    private void Link_Click(object s, RoutedEventArgs e) { if (ChosenList != null) DialogResult = true; }
    private void Cancel_Click(object s, RoutedEventArgs e) => DialogResult = false;
}

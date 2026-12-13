using System.Windows;
using System.Windows.Controls;
using ListPad.Core.ViewModels;
namespace ListPad.Views;

/// <summary>The card shelf. It owns the card list and the List/Grid panel
/// swap; the editor instance is never recreated when the panel changes,
/// so selection and scroll survive.</summary>
public partial class CardShelf : UserControl
{
    public CardShelf() { InitializeComponent(); }
    private MainViewModel Vm => (MainViewModel)DataContext;
    public ListBox ListsControl => ListsBox;

    /// <summary>List view stacks cards full-width on a recycling
    /// virtualizing panel; Grid view uses a WrapPanel with a fixed item
    /// width so cards land in two columns. WrapPanel cannot virtualize;
    /// that is the accepted Grid trade-off.</summary>
    public void ApplyViewMode()
    {
        if (Vm.IsGridView)
        {
            var f = new FrameworkElementFactory(typeof(WrapPanel));
            f.SetValue(WrapPanel.ItemWidthProperty, 174.0);
            ListsBox.ItemsPanel = new ItemsPanelTemplate(f);
        }
        else
        {
            var f = new FrameworkElementFactory(typeof(VirtualizingStackPanel));
            ListsBox.ItemsPanel = new ItemsPanelTemplate(f);
        }
    }

    /// <summary>Returns focus to the selected card (compact Back path).</summary>
    public void FocusSelectedCard()
    {
        ListsBox.Focus();
        if (ListsBox.SelectedItem != null)
        {
            ListsBox.ScrollIntoView(ListsBox.SelectedItem);
            var container = ListsBox.ItemContainerGenerator.ContainerFromItem(ListsBox.SelectedItem) as ListBoxItem;
            container?.Focus();
        }
    }
}

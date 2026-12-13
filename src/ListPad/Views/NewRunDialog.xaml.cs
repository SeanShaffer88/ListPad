using System.Windows;
namespace ListPad.Views;

/// <summary>The new-run options dialog: the only choice is whether due
/// dates carry. Default is no.</summary>
public partial class NewRunDialog : Window
{
    public bool CarryDueDates => CarryDueDatesBox.IsChecked == true;

    public NewRunDialog(string listTitle)
    {
        InitializeComponent();
        IntroText.Text = $"Start a new run of '{listTitle}'? The new list has the same items, all unchecked. The current list stays as it is.";
    }

    private void Ok_Click(object s, RoutedEventArgs e) => DialogResult = true;
    private void Cancel_Click(object s, RoutedEventArgs e) => DialogResult = false;
}

using System.Windows; using System.Windows.Controls; using ListPad.Core.Models;
namespace ListPad.Views;
public partial class CategoryDialog : Window
{
    public Category? Result { get; private set; }
    public CategoryDialog()
    {
        InitializeComponent();
        Loaded += (_, _) => NameBox.Focus();
    }
    // Create stays disabled until the name has text; Enter (IsDefault) then
    // confirms, Esc (IsCancel) cancels.
    private void NameBox_TextChanged(object s, TextChangedEventArgs e) => CreateButton.IsEnabled = !string.IsNullOrWhiteSpace(NameBox.Text);
    private void Ok_Click(object s, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(NameBox.Text)) return;
        Result = new Category { Name = NameBox.Text.Trim(), ColorHex = string.IsNullOrWhiteSpace(ColorBox.Text) ? "#DC2645" : ColorBox.Text.Trim() };
        DialogResult = true;
    }
    private void Cancel_Click(object s, RoutedEventArgs e) => DialogResult = false;
    private void PickCrimson(object s, RoutedEventArgs e) => ColorBox.Text = "#DC2645";
    private void PickAmber(object s, RoutedEventArgs e) => ColorBox.Text = "#E8A33D";
    private void PickGreen(object s, RoutedEventArgs e) => ColorBox.Text = "#7FB069";
    private void PickTeal(object s, RoutedEventArgs e) => ColorBox.Text = "#4EC9B0";
    private void PickViolet(object s, RoutedEventArgs e) => ColorBox.Text = "#B48EAD";
}

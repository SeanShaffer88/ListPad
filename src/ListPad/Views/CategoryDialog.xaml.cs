using System.Windows; using System.Windows.Controls; using ListPad.Core.Models;
namespace ListPad.Views;
public partial class CategoryDialog : Window
{
    public Category? Result { get; private set; }
    public CategoryDialog()
    {
        InitializeComponent();
        MaxHeight = SystemParameters.WorkArea.Height * 0.92;
        Loaded += (_, _) => NameBox.Focus();
        UpdatePreview();
    }
    // Create stays disabled until the name has text AND the colour is a
    // valid hex value; Enter (IsDefault) then confirms, Esc (IsCancel)
    // cancels.
    private void NameBox_TextChanged(object s, TextChangedEventArgs e) { UpdatePreview(); }
    private void ColorBox_TextChanged(object s, TextChangedEventArgs e) { UpdatePreview(); }

    /// <summary>Live preview: the sample chip paints in the entered colour
    /// and carries the entered name, so the result is visible before
    /// saving. An invalid hex value shows an error and blocks Create.</summary>
    private void UpdatePreview()
    {
        if (CreateButton == null) return;
        var hex = string.IsNullOrWhiteSpace(ColorBox.Text) ? "#DC2645" : ColorBox.Text.Trim();
        var valid = TryParseColor(hex, out var color);
        HexError.Visibility = valid ? Visibility.Collapsed : Visibility.Visible;
        if (valid)
        {
            PreviewChip.BorderBrush = new System.Windows.Media.SolidColorBrush(color);
            PreviewChipText.Foreground = new System.Windows.Media.SolidColorBrush(color);
        }
        PreviewChipText.Text = string.IsNullOrWhiteSpace(NameBox.Text) ? "Category" : NameBox.Text.Trim();
        CreateButton.IsEnabled = valid && !string.IsNullOrWhiteSpace(NameBox.Text);
    }
    private static bool TryParseColor(string hex, out System.Windows.Media.Color color)
    {
        color = default;
        try { color = (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(hex); return true; }
        catch { return false; }
    }
    private void Ok_Click(object s, RoutedEventArgs e)
    {
        if (string.IsNullOrWhiteSpace(NameBox.Text)) return;
        if (!TryParseColor(string.IsNullOrWhiteSpace(ColorBox.Text) ? "#DC2645" : ColorBox.Text.Trim(), out _)) return;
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

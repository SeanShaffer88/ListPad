using System.Windows;
namespace ListPad.Views;
/// <summary>Small one-field prompt (for example, a template name).</summary>
public partial class PromptDialog : Window
{
    public string Value => ValueBox.Text.Trim();
    public PromptDialog(string title, string label, string initial = "")
    {
        InitializeComponent();
        MaxHeight = SystemParameters.WorkArea.Height * 0.92;
        Title = title;
        LabelText.Text = label;
        ValueBox.Text = initial;
        Loaded += (_, _) => { ValueBox.Focus(); ValueBox.SelectAll(); };
    }
    private void Ok_Click(object s, RoutedEventArgs e) => DialogResult = Value.Length > 0;
    private void Cancel_Click(object s, RoutedEventArgs e) => DialogResult = false;
}

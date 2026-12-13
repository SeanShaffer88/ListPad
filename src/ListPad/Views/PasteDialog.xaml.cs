using System.IO;
using System.Windows;
using ListPad.Core.Models;
using ListPad.Core.Services;
namespace ListPad.Views;

/// <summary>The paste preview dialog. It returns the text and the
/// chosen target; the view model does the atomic append. The Inbox is
/// the default target and is listed first (created only when the paste
/// is confirmed).</summary>
public partial class PasteDialog : Window
{
    public string PastedText => TextInput.Text;
    /// <summary>Null means "the Inbox".</summary>
    public int? TargetListId { get; private set; }

    public PasteDialog(IEnumerable<PadList> lists, int? preselectedListId)
    {
        InitializeComponent();
        var targets = new List<PadList> { new() { Id = 0, Title = "Inbox (quick capture)" } };
        targets.AddRange(lists.Where(l => !l.IsArchived));
        TargetBox.ItemsSource = targets;
        TargetBox.SelectedIndex = 0;
        if (preselectedListId is int id)
        {
            var match = targets.FirstOrDefault(t => t.Id == id);
            if (match != null) TargetBox.SelectedItem = match;
        }
        UpdateCount();
    }

    private void FromClipboard_Click(object s, RoutedEventArgs e)
    {
        // The one clipboard read in the app, behind this explicit press.
        if (Clipboard.ContainsText()) TextInput.Text = Clipboard.GetText();
    }

    private void TextInput_TextChanged(object s, System.Windows.Controls.TextChangedEventArgs e) => UpdateCount();

    private void UpdateCount()
    {
        try
        {
            var n = DeskRules.ParsePaste(TextInput.Text).Count;
            CountText.Text = n == 0 ? "No items yet." : $"{n} item{(n == 1 ? "" : "s")} will be added.";
        }
        catch (InvalidDataException ex) { CountText.Text = ex.Message; }
    }

    private void Ok_Click(object s, RoutedEventArgs e)
    {
        var target = TargetBox.SelectedItem as PadList;
        TargetListId = target == null || target.Id == 0 ? null : target.Id;
        DialogResult = true;
    }
    private void Cancel_Click(object s, RoutedEventArgs e) => DialogResult = false;
}

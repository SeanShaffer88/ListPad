using ListPad.Core.Models;
using ListPad.Core.Services;
using ListPad.Core.ViewModels;
using Xunit;
namespace ListPad.Tests;

/// <summary>Phase 1 (desk redesign): layout state rules and the distinct
/// empty states. The WPF rendering of these states is Unverified on
/// Linux; the state logic is proven here.</summary>
public class DeskLayoutTests
{
    [Fact]
    public void WideModeShowsAllThreePanes()
    {
        var layout = new DeskLayoutState();
        Assert.False(layout.IsCompact);
        Assert.True(layout.ShowRail);
        Assert.True(layout.ShowShelf);
        Assert.True(layout.ShowEditor);
    }

    [Fact]
    public void CompactModeShowsShelfOrEditorNeverBoth()
    {
        var layout = new DeskLayoutState();
        Assert.True(layout.OnWindowWidthChanged(800));
        Assert.True(layout.IsCompact);
        Assert.False(layout.ShowRail);
        Assert.True(layout.ShowShelf);
        Assert.False(layout.ShowEditor);
        layout.OnListOpened();
        Assert.False(layout.ShowShelf);
        Assert.True(layout.ShowEditor);
        layout.BackToShelf();
        Assert.True(layout.ShowShelf);
        Assert.False(layout.ShowEditor);
    }

    [Fact]
    public void ResizeWithinAModeDoesNotReportAFlip()
    {
        var layout = new DeskLayoutState();
        Assert.True(layout.OnWindowWidthChanged(800));
        Assert.False(layout.OnWindowWidthChanged(700));
        Assert.False(layout.OnWindowWidthChanged(850));
        Assert.True(layout.OnWindowWidthChanged(1200));
        Assert.True(layout.ShowRail && layout.ShowShelf && layout.ShowEditor);
    }

    [Fact]
    public void ManualRailCollapseHidesRailInWideMode()
    {
        var layout = new DeskLayoutState { RailCollapsed = true };
        Assert.False(layout.ShowRail);
        Assert.True(layout.ShowShelf);
        Assert.True(layout.ShowEditor);
        Assert.True(layout.ShowRailToggle);
    }
}

public class EmptyStateTests : IClassFixture<Fixture>
{
    private readonly Fixture _f;
    public EmptyStateTests(Fixture f) => _f = f;

    [Fact]
    public async Task EmptyCollectionFilteredEmptyAndClearFilters()
    {
        var vm = new MainViewModel(_f.Svc);
        await vm.LoadAsync();
        var baseline = vm.Lists.Count;
        Assert.Equal(baseline == 0, vm.IsCollectionEmpty);

        await vm.NewListAsync();
        Assert.False(vm.IsCollectionEmpty);
        Assert.False(vm.IsFilteredEmpty);

        vm.SearchText = "no-such-text-zzz";
        Assert.True(vm.IsFilteredEmpty);
        Assert.False(vm.IsCollectionEmpty);

        vm.ShowHidden = false;
        vm.ClearFilters();
        Assert.False(vm.IsFilteredEmpty);
        Assert.Equal("", vm.SearchText);
        Assert.False(vm.ShowHidden); // Clearing filters must not reveal hidden lists.
        Assert.Equal(SmartFilter.All, vm.CurrentFilter);

        await vm.DeleteSelectedAsync();
    }

    [Fact]
    public async Task SampleListIsCreatedOnlyOnDemand()
    {
        using var t = new TempDb();
        var vm = new MainViewModel(t.Svc);
        await vm.LoadAsync();
        Assert.True(vm.IsCollectionEmpty); // Nothing was inserted for us.
        await vm.CreateSampleListAsync();
        Assert.False(vm.IsCollectionEmpty);
        var sample = Assert.Single(vm.Lists);
        Assert.Equal(3, sample.Items.Count);
        Assert.Contains(sample.Items, i => i.IsChecked);
    }

    [Fact]
    public async Task ClearFiltersKeepsShowHiddenOnWhenItWasOn()
    {
        using var t = new TempDb();
        var vm = new MainViewModel(t.Svc);
        await vm.LoadAsync();
        await vm.NewListAsync();
        vm.ShowHidden = true;
        vm.SearchText = "zzz";
        vm.ClearFilters();
        Assert.True(vm.ShowHidden); // Untouched either way.
    }
}

public class Phase1ShellIntegrityTests
{
    private static string RepoRoot()
    {
        var dir = AppContext.BaseDirectory;
        while (dir != null && !File.Exists(Path.Combine(dir, "ListPad.sln"))) dir = Directory.GetParent(dir)?.FullName;
        Assert.NotNull(dir);
        return dir!;
    }

    [Fact]
    public void MainWindowHostsTheFourDeskControls()
    {
        var root = RepoRoot();
        var xaml = File.ReadAllText(Path.Combine(root, "src", "ListPad", "Views", "MainWindow.xaml"));
        Assert.Contains("DeskToolbar", xaml);
        Assert.Contains("DeskRail", xaml);
        Assert.Contains("CardShelf", xaml);
        Assert.Contains("ChecklistEditor", xaml);
        foreach (var name in new[] { "DeskToolbar.xaml", "DeskRail.xaml", "CardShelf.xaml", "ChecklistEditor.xaml" })
            Assert.True(File.Exists(Path.Combine(root, "src", "ListPad", "Views", name)), name + " is missing.");
    }

    [Fact]
    public void ShelfAndEditorDoNotWrapListsInAnOuterScrollViewer()
    {
        var root = RepoRoot();
        var shelf = File.ReadAllText(Path.Combine(root, "src", "ListPad", "Views", "CardShelf.xaml"));
        Assert.DoesNotContain("<ScrollViewer", shelf);
        Assert.Contains("VirtualizationMode=\"Recycling\"", shelf);
        var editor = File.ReadAllText(Path.Combine(root, "src", "ListPad", "Views", "ChecklistEditor.xaml"));
        Assert.Contains("VirtualizationMode=\"Recycling\"", editor);
        Assert.Contains("Back to lists", editor);
    }

    [Fact]
    public void DialogsCapToTheWorkAreaNotAFixedPixelHeight()
    {
        var root = RepoRoot();
        var views = Path.Combine(root, "src", "ListPad", "Views");
        foreach (var name in new[] { "CategoryDialog.xaml", "SettingsDialog.xaml", "PromptDialog.xaml" })
            Assert.DoesNotContain("MaxHeight=\"900\"", File.ReadAllText(Path.Combine(views, name)));
        foreach (var name in new[] { "CategoryDialog.xaml.cs", "SettingsDialog.xaml.cs", "PromptDialog.xaml.cs" })
            Assert.Contains("SystemParameters.WorkArea", File.ReadAllText(Path.Combine(views, name)));
    }

    [Fact]
    public void CategoryDialogHasNamedSwatchesPreviewAndHexValidation()
    {
        var root = RepoRoot();
        var views = Path.Combine(root, "src", "ListPad", "Views");
        var xaml = File.ReadAllText(Path.Combine(views, "CategoryDialog.xaml"));
        Assert.Contains("Custom color (hex)", xaml);
        Assert.Contains("PreviewChip", xaml);
        Assert.Contains("Colour Crimson", xaml);
        var code = File.ReadAllText(Path.Combine(views, "CategoryDialog.xaml.cs"));
        Assert.Contains("TryParseColor", code);
        Assert.Contains("UpdatePreview", code);
    }

    [Fact]
    public void DataActionsLiveUnderSettingsNotTheRail()
    {
        var root = RepoRoot();
        var views = Path.Combine(root, "src", "ListPad", "Views");
        var rail = File.ReadAllText(Path.Combine(views, "DeskRail.xaml"));
        Assert.DoesNotContain("Export DB", rail);
        Assert.DoesNotContain("Backup (ZIP)", rail);
        var settings = File.ReadAllText(Path.Combine(views, "SettingsDialog.xaml"));
        Assert.Contains("Export DB", settings);
        Assert.Contains("Restore (ZIP)", settings);
    }
}

using CommunityToolkit.Mvvm.ComponentModel;
namespace ListPad.Core.ViewModels;

/// <summary>
/// Desk layout view-state (Phase 1). Pure state and rules; the WPF shell
/// turns it into column widths and visibility, so the layout logic is
/// testable without a window.
///
/// Wide mode: rail + shelf + editor side by side. The rail can also be
/// collapsed by hand. Compact mode (window narrower than
/// <see cref="CompactThreshold"/> device-independent pixels): the shelf
/// OR the editor shows, never both; the rail becomes a flyout. Switching
/// modes never recreates the editor — the shell keeps one instance and
/// only changes widths/visibility — so selection, draft text, focus, and
/// scroll survive a resize.
/// </summary>
public partial class DeskLayoutState : ObservableObject
{
    public const double CompactThreshold = 900;

    /// <summary>True when the window is below the compact threshold.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowRail))]
    [NotifyPropertyChangedFor(nameof(ShowShelf))]
    [NotifyPropertyChangedFor(nameof(ShowEditor))]
    [NotifyPropertyChangedFor(nameof(ShowRailToggle))]
    private bool _isCompact;

    /// <summary>Manual rail collapse (wide mode). Persisted by the shell
    /// if it wants to; the state itself is session-only.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowRail))]
    private bool _railCollapsed;

    /// <summary>Compact mode only: true shows the editor, false shows the
    /// shelf. Set when a list is opened; cleared by Back.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowShelf))]
    [NotifyPropertyChangedFor(nameof(ShowEditor))]
    private bool _compactShowEditor;

    /// <summary>Compact mode only: the rail flyout is open.</summary>
    [ObservableProperty] private bool _railFlyoutOpen;

    public bool ShowRail => !IsCompact && !RailCollapsed;
    /// <summary>The rail is reachable in compact mode through the flyout,
    /// and in wide mode through the collapse toggle.</summary>
    public bool ShowRailToggle => IsCompact || RailCollapsed;
    public bool ShowShelf => !IsCompact || !CompactShowEditor;
    public bool ShowEditor => !IsCompact || CompactShowEditor;

    /// <summary>Feed the window width (device-independent pixels) in.
    /// Returns true when the compact/wide mode flipped, so the shell only
    /// moves focus on a real mode change, never on a harmless resize.</summary>
    public bool OnWindowWidthChanged(double widthDip)
    {
        var compact = widthDip < CompactThreshold;
        if (compact == IsCompact) return false;
        IsCompact = compact;
        if (!compact) RailFlyoutOpen = false;
        return true;
    }

    /// <summary>A list was opened. In compact mode that navigates to the
    /// editor; in wide mode nothing changes.</summary>
    public void OnListOpened()
    {
        if (IsCompact) CompactShowEditor = true;
    }

    /// <summary>Back to the shelf (compact mode). The shell returns focus
    /// to the previously selected card after calling this.</summary>
    public void BackToShelf()
    {
        if (IsCompact) CompactShowEditor = false;
    }
}

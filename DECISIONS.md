# Decisions

Adaptations of the supplied brief under SEAN's standing rules. Each one overrides the brief where they conflict.

1. **Stack.** WPF on .NET 9, C# self-contained single-file `win-x64` publish (`PublishSingleFile`, `SelfContained`, `RuntimeIdentifier=win-x64` on the app project), per Adaptive Engineering Contract V4.0 sanctioned alternate. WinUI 3 is banned and was not used, despite the brief listing it as an alternative.
2. **Dependencies.** Only the brief-approved packages: `CommunityToolkit.Mvvm` and `Microsoft.Data.Sqlite`. Microsoft.Data.Sqlite is used directly, not EF Core. `GongSolutions.WPF.DragDrop` was NOT added — drag-and-drop is native WPF plus Move Up/Down commands. Test projects use the standard xUnit stack (`xUnit`, `Microsoft.NET.Test.Sdk`, `xunit.runner.visualstudio`) — noted here as the approved test stack.
3. **Domain class name.** The brief names the list entity `List`, which clashes with `System.Collections.Generic.List`. It is named `PadList` in code. Items are `ListItem`, categories are `Category`.
4. **Testability split.** Three projects: `ListPad.Core` (net9.0, no WPF — models, data, pure filter/sort/search/reorder logic, and all ViewModels), `ListPad` (net9.0-windows WPF shell — views, converters, drag-and-drop, dialogs only), and `ListPad.Tests` (net9.0, xUnit, temp-file SQLite). ViewModels live in Core so they are testable on Linux.
5. **No release workflow.** `release.yml` is intentionally out of v0.1.0. Only `ci.yml` (windows-latest build + test) ships. The release shape — portable zip, checksum file, and whether an installer is wanted — is decided later. The app has no installer yet.
6. **Schema versioning.** SQLite uses `PRAGMA user_version = 1` with tables/indexes created on first run and a migration stub path (raise user_version and add a step in `SqliteDataService.InitializeAsync`). App settings JSON carries `schema_version`.
7. **Export/import included.** The brief listed database export/import as a future enhancement (§5.3). Simple export/import commands were cheap on top of the file-based SQLite store, so they are included in v0.1.0.
8. **Grid view.** Implemented by switching the middle pane panel in code-behind (WrapPanel) driven by the same `IsGridView` state as `Ctrl+G`; the card template is shared.

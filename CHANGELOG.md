# Changelog

## [Unreleased]

- A new checklist icon makes ListPad easier to find on the taskbar.

## [0.1.3] - 2026-12-02

- Hide lists: a list can be hidden from the detail pane (Hide / Unhide). Hidden lists stay out of the list views, smart filters, and search until you turn on the eye toggle in the top bar ("Show hidden lists"). Shown hidden lists are dimmed and carry a HIDDEN chip on the card. Stored as a new `IsHidden` column; the database schema moves to version 2 with a migration that keeps all existing data.
- Expand / collapse all: two buttons above the list of lists expand or collapse every card at once. Each card's chevron now works on its own too — collapsed cards show just the title and details row.
- Read mode: the detail pane has a Read toggle. Read mode shows the list's items formatted and read-only — `#` headings, `**bold**`, `*italic*`, `++underline++`, and `•` bullets render the way Leafpad shows them. Edit mode is the same editable view as before.
- Backup / restore as ZIP: Backup (ZIP) and Restore (ZIP) in the navigation pane. A backup is one ZIP file holding a JSON snapshot of all lists, categories, items, and settings. Restore replaces everything after a confirmation, and a bad or foreign backup file is rejected before anything is changed.

## [0.1.2] - 2026-12-02

- New theme: charcoal + crimson, modeled on Leafpad's card layout. This replaces the VS Code Dark Modern blue theme. Window `#232323`, panels `#2B2B2B`, cards `#333333`, borders `#404040`, text `#E8E8E8`, accent crimson `#DC2645`.
- Lists now show as Leafpad-style cards in both List and Grid view: rounded corners, a pin mark on pinned lists, a date and time row, a category chip in the category's own color, and a short preview of the first items. The selected card gets a crimson border.
- Buttons are now quiet charcoal with a subtle border. Crimson fill is kept for the one main action in a view (New List, Add, Create). Item move and delete buttons are small and quiet too.
- Fixed the top-right of the main window: the Grid view toggle had no theme style and fell back to a small light Windows control that looked clipped next to Settings. It is now themed, and the top bar has proper padding and minimum widths so nothing clips.
- Category colors were re-picked to sit well on charcoal, and the default category color is now crimson instead of blue.
- PortableApps.com Format asset is back (`ListPadPortable_0.1.2.0.paf.exe`), built with the fixed CrimsonInstall v0.8.1 packager. Release now ships Setup.exe + Portable.zip + .paf.exe + SHA256SUMS.txt.

## [0.1.1] - 2026-12-02

- CrimsonInstall Setup.exe installer added (`ListPad-v0.1.1-x64-Setup.exe`).
- Portable mode: a `portable.txt` next to the exe keeps data in a `Data` folder beside it (or the PortableApps.com `Data` folder in the PAF layout) instead of `%LOCALAPPDATA%`.
- Release now ships Setup.exe + Portable.zip + SHA256SUMS.txt.

## [0.1.0] - 2026-12-02

- First local build.
- Three-pane WPF shell with VS Code Dark Modern theme.
- Lists and checkable items with due date and priority.
- Categories with names and colors, pinning, archive, smart filters, and live search.
- List/Grid view toggle, keyboard shortcuts, drag-and-drop reorder with Move Up/Down fallback.
- Local SQLite storage, JSON settings with schema_version, and database export/import.

# Changelog

## [0.3.0] - 2026-12-13

- Add Start new run. It makes a fresh copy of a checklist with every item unchecked. Due dates are left out unless you choose to keep them.
- Add Undo for deletes and pastes. After you delete a list or an item, or paste items, select Undo or press Ctrl+Z. Undo holds the last 10 actions. In a text field, Ctrl+Z still undoes text, as normal. If the data changed since the action, Undo says so and changes nothing.
- Make restore safe. The restore dialog shows the backup date, format version, and counts before you choose. Restore as a copy adds the backup next to your current lists. Replace everything asks again, writes a safety backup of your current data first, and never takes the backup file's theme or auto-backup settings.
- Tighten auto-backup cleanup. Old auto backups are removed only when the file name matches and the file checks out as a real ListPad backup. Other files are left alone.

- Add linked checklists. An item can link to another checklist, or turn into a new checklist with the item's text as its title. The item stays a normal row in its own list. Nothing is copied or moved.
- A linked item shows the target name and its progress, such as 3 of 5 done. Select the chip to open the target. Select Unlink to remove only the link.
- Links cannot loop. A link that would create a circle of checklists is refused.
- Delete a target list and its links are cleared. The items that linked to it stay in place.
- Archived lists open read-only, with a Restore button. A link to a hidden list does not reveal it. You are told to turn on Show hidden first.
- Restore a backup and links are rebuilt with the new list IDs. A link whose target is not in the backup is left out and named in a report.

- Add quick capture. Paste a checklist from text you choose, with a preview and a target list. Lines that start with - [x] or - [ ] keep their check state. With no target, items go to a new Inbox list. The app reads the clipboard only when you press Paste inside the dialog.
- Add an Inbox. It is a normal list with a protected identity. It is created only when you capture something, and there can be only one.
- Add a Due view. It lists incomplete items due today or earlier, grouped as Overdue and Due today. Pick a row to open the exact item.
- Rename the Today view to Edited today. It uses your local date, not the UTC date.
- Search now returns rows. One row per matching list and per matching item. Open a row to go to the exact item.
- Add saved views. Save the current filters under a name, then pin, rename, open, or delete the view. Views are stored with your lists and ride in backups.
- Item edits now save at once. Checks, due dates, and priorities write to the database when you change them. Item text saves when you leave the field. A failed save is shown in the status line and the change is undone on screen.
- Add a due date picker to each item row.

- Build the desk. The window is now a toolbar, a slim rail, a card shelf, and a checklist editor. Each part is its own control and keeps its state when the layout changes.
- Add a compact mode. In a narrow window you see the list shelf or the checklist, with a Back button to return. The rail opens as a flyout.
- Add a rail collapse button for wide windows.
- Split the empty states. An empty collection offers a new list and an optional sample list. A filtered-to-zero view offers Clear filters. An empty checklist says how to add the first item.
- Move database and backup actions into Settings, under Data.
- Improve the category dialog. Colors have names, a live preview shows the name in the picked color, and a custom hex value is checked before you can save.
- Cap dialogs to the screen work area, not a fixed pixel height.

- Move to .NET 10 LTS. The app still ships as one self-contained Windows file.
- Make every save atomic. A failed write can no longer leave half a list, half a restore, or half a paste behind.
- Fix restore. It now runs as one change and keeps the backup's own dates.
- Keep old backups working. Backups from the first backup format and the current format both verify and restore. A changed backup is still refused.
- Refuse a database from a newer ListPad. The app says why and changes nothing.
- Make the safety copy before a database upgrade a true snapshot. No saved change can be lost from the copy.
- Check a database file before import. A foreign or newer file is refused before your data changes.
- Write backups safely. A new backup is checked on disk before it counts, and it never deletes an old backup to take its place.
- Fix the Delete key. It now deletes a list only when focus is on the list cards. It never deletes while you type in a box or use a drop-down.
- Setup is now built with CrimsonInstall 0.17.0.

## [0.2.1] - 2026-12-13

- Setup is now built with CrimsonInstall 0.17.0.
- Fix the New Category dialog. It now shows its Create and Cancel buttons at any screen scale. Create stays off while the name is empty. Enter confirms. Esc cancels.
- Fix all dialogs. Each dialog now fits its content. The action buttons sit at the bottom and stay fully visible. No dialog needs a scroll to reach its buttons.
- Fix drop-down lists. The theme box in Settings and the priority box now paint from the theme in all states. Text stays readable in the closed box, in the open list, and on the selected row. The fix covers all three themes.
- Fix the Settings folder field. The folder box and the Browse button now work only while the daily backup is on. Both read as clearly off while it is off.
- Fix the template buttons. New List from Template and Delete Template now stay off while no template is selected.

## [0.2.0] - 2026-12-13

- Add a migration framework. The database now moves through ordered steps. Each step runs in one transaction. A failed step leaves the database at the last good version. The app writes a safety copy before it migrates an old database.
- Move the database to schema version 3. The new step adds tags and templates. Old data stays intact.
- Add a checksum to each backup. Restore checks the checksum, the schema, and the file shape first. A bad or changed backup is refused. Your current data stays as it is.
- Add tags. You can tag a list and tag an item. The side bar lists all tags. Pick a tag to filter the lists.
- Improve search. Search now reaches archived lists. Category, tag, state, and text filters work together.
- Add per-list export. You can export one list to Markdown, CSV, or HTML. You can import a Markdown or CSV file as a new list.
- Add automatic backup. It is off by default. Turn it on in Settings and pick a folder. The app writes one backup per day and keeps the newest 7.
- Add list templates. Save any list as a template. Make a new list from a template with one action. Templates stay in backups.
- Add two themes. Settings now offers Charcoal Crimson, Light, and High Contrast. Your choice is saved.
- Add full keyboard flow. Ctrl+Shift+N makes a category. Ctrl+Up and Ctrl+Down move the selected item. Settings lists all keys.
- Add names and help text for screen readers on the controls that lacked them. The priority box now shows its values.
- Add a Settings dialog. It holds the theme pick, the automatic backup controls, and the key list.

## [0.1.4] - 2026-12-13

- Fix the detail pane. It now hides all controls when no list is selected. It shows a clear empty-state text.
- Fix the Add button. It stays off while the item box is empty.
- Fix the Delete key action. It stays off when no list is selected.
- Hide the expand-all and collapse-all buttons when no list exists. Each button now has an accessible name.
- Add a DATA heading in the side bar. Export, Import, Backup, and Restore now sit under DATA. They no longer sit under CATEGORIES.
- Add a "Search lists" placeholder to the search box. The box now has a tooltip and an accessible name.
- Make the title plain text. It no longer looks like an input box.
- Add state text to the eye toggle and the Grid toggle. Each toggle now shows its state in a tooltip and has an accessible name.
- Set the empty-state text color and size in the view. The text no longer depends on a default style.
- Remove the plain Portable.zip asset. The release now ships Setup.exe and the .paf.exe file only, plus SHA256SUMS.txt.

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

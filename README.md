# ListPad

Make and organize lists on Windows, with categories, due dates, and offline storage.

**On this page:** [Start here](#start-here) · [Guide](#help-and-reference)

## Start here

Choose the Windows installer, portable ZIP, or PortableApps edition. Create a list and add your first item.

[Downloads](https://github.com/SeanShaffer88/ListPad/releases)

TL;DR: A fast, offline Windows app for lists. No account. No cloud. No telemetry.

## Help and reference

<details>
<summary>Usage and troubleshooting</summary>

## What it does

- Create, edit, delete, and reorder lists and list items.
- Check items off. Set a due date and priority (Low, Normal, High).
- Group lists into categories with custom names and colors.
- Pin lists to the top. Lists sort pinned first, then by last edited time.
- Filter by All, Pinned, Today, or Archived.
- Search list titles and item text as you type.
- Switch between List view and Grid view.
- Archive a list instead of deleting it. Find it later in Archived.
- Hide a list to keep it out of the way. The eye toggle in the top bar shows hidden lists again (dimmed, with a HIDDEN chip). Hidden lists stay out of views, filters, and search while hidden.
- Expand or collapse every card at once with the buttons above the list of lists, or use a card's own chevron.
- Read mode in the detail pane renders item text formatted and read-only: `#` headings, `**bold**`, `*italic*`, `++underline++`, and `•` bullets.
- Export and import the database file from the navigation pane.
- Back up everything to one ZIP file, and restore from it, from the navigation pane.

## Backup format

A backup is a ZIP with one file in it, `backup.json`. The JSON has an `app` marker (`"ListPad"`), a `schemaVersion` (currently 1), the export time, and the full state: `categories`, `lists` (each with its `items`), and `settings`. Restore replaces all current lists and categories with the backup. The file is fully checked before anything changes, so a bad or foreign file is refused and your data is left alone.

## Look

The theme is charcoal + crimson, modeled on Leafpad's cards. Window `#232323`, panels `#2B2B2B`, cards `#333333`, borders `#404040`, text `#E8E8E8`, accent crimson `#DC2645`. Each list is a rounded card with a pin mark when pinned, a date and time row, a category chip in the category's own color, and a short preview of its first items. Buttons are quiet charcoal; crimson is kept for the one main action in a view. The layout is three panes: navigation, list of lists, and list detail.

## Keys

- `Ctrl+N` — new list
- `Ctrl+F` — focus search
- `Ctrl+G` — toggle List/Grid view
- `Delete` — delete the selected list, after confirmation
- Drag items to reorder, or use the up/down buttons on an item.

## Data

All data is local. The database is at `%LOCALAPPDATA%\ListPad\listpad.db` (SQLite). Settings are in `settings.json` next to it, with a `schema_version`. The app saves as you work. Portable builds (the zip and the .paf.exe) carry a `portable.txt` next to the exe: data then lives in a `Data` folder with the program, never in `%LOCALAPPDATA%`.

## Status — honest notes

- Core logic and data layer: tested on Linux with SQLite. Tests pass.
- WPF compile: **Verified** — since v0.1.0 the `ci.yml` workflow builds the full solution and runs tests on `windows-latest`, and it is green.
- Windows runtime (the app actually running on a PC): launch and the main window were field-verified on v0.1.1 from SEAN's screenshot on 2026-12-02. The v0.1.2 charcoal + crimson look is **Unverified** until he runs it.
- v0.1.3 features (hide lists, expand/collapse all, read mode, ZIP backup/restore): Core logic, the schema v2 migration, and the backup round-trip are covered by the test suite. The WPF wiring and the rendered look are **Unverified** until the Windows CI gate and a real run.
- Installing the .paf.exe through the PortableApps.com Platform: **Unverified**.
- Release shape: tag-only via `release.yml` — `ListPad-v{VERSION}-x64-Setup.exe` (CrimsonInstall) + `ListPad-v{VERSION}-x64-Portable.zip` + `ListPadPortable_{VERSION}.0.paf.exe` + `SHA256SUMS.txt`. See DECISIONS.md.
- Startup time and memory targets from the brief are **Unverified** until measured on Windows.

</details>

<details>
<summary>Build, tests and automation</summary>

## Build

You need Windows and the .NET 9 SDK (or Visual Studio 2022).

```powershell
dotnet build ListPad.sln -c Release
dotnet test tests/ListPad.Tests/ListPad.Tests.csproj -c Release
dotnet publish src/ListPad/ListPad.csproj -c Release -r win-x64 --self-contained true
```

The app project publishes as a self-contained single-file `win-x64` executable.

</details>

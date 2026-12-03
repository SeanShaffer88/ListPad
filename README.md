# ListPad

TL;DR: A fast, offline Windows app for lists. No account. No cloud. No telemetry.

## What it does

- Create, edit, delete, and reorder lists and list items.
- Check items off. Set a due date and priority (Low, Normal, High).
- Group lists into categories with custom names and colors.
- Pin lists to the top. Lists sort pinned first, then by last edited time.
- Filter by All, Pinned, Today, or Archived.
- Search list titles and item text as you type.
- Switch between List view and Grid view.
- Archive a list instead of deleting it. Find it later in Archived.
- Export and import the database file from the navigation pane.

## Look

The theme is VS Code Dark Modern. Background `#1F1F1F`, surface `#2D2D2D`, text `#CCCCCC`, accent `#569CD6`. The layout is three panes: navigation, list of lists, and list detail.

## Keys

- `Ctrl+N` — new list
- `Ctrl+F` — focus search
- `Ctrl+G` — toggle List/Grid view
- `Delete` — delete the selected list, after confirmation
- Drag items to reorder, or use the up/down buttons on an item.

## Data

All data is local. The database is at `%LOCALAPPDATA%\ListPad\listpad.db` (SQLite). Settings are in `settings.json` next to it, with a `schema_version`. The app saves as you work. The portable zip carries a `portable.txt` next to the exe: data then lives in a `Data` folder with the program, never in `%LOCALAPPDATA%`.

## Build

You need Windows and the .NET 9 SDK (or Visual Studio 2022).

```powershell
dotnet build ListPad.sln -c Release
dotnet test tests/ListPad.Tests/ListPad.Tests.csproj -c Release
dotnet publish src/ListPad/ListPad.csproj -c Release -r win-x64 --self-contained true
```

The app project publishes as a self-contained single-file `win-x64` executable.

## Status — honest notes

- Core logic and data layer: tested on Linux with SQLite. Tests pass.
- WPF compile: **Verified** — since v0.1.0 the `ci.yml` workflow builds the full solution and runs tests on `windows-latest`, and it is green.
- Windows runtime (the app actually running on a PC): still **Unverified**.
- A PortableApps.com (.paf.exe) build is not shipped yet: the official PortableApps.com Installer is an interactive wizard and cannot run in CI. The portable data mode it would use is in the app and tested.
- Release shape: tag-only via `release.yml` — `ListPad-v{VERSION}-x64-Setup.exe` (CrimsonInstall) + `ListPad-v{VERSION}-x64-Portable.zip` + `SHA256SUMS.txt`. See DECISIONS.md.
- Startup time and memory targets from the brief are **Unverified** until measured on Windows.

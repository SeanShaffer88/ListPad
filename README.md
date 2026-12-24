<div align="center">

<h1>ListPad</h1>
<p><strong>Keep your lists, priorities and due dates together with offline storage.</strong></p>
<p><a href="https://github.com/SeanShaffer88/ListPad/releases/download/v0.3.0/ListPad-v0.3.0-x64-Setup.exe">Windows Setup</a> · <a href="https://github.com/SeanShaffer88/ListPad/releases/download/v0.3.0/ListPadPortable_0.3.0.0.paf.exe">PortableApps</a> · <a href="https://github.com/SeanShaffer88/ListPad/releases/download/v0.3.0/SHA256SUMS.txt">SHA-256</a> · <a href="https://github.com/SeanShaffer88/ListPad/releases/tag/v0.3.0">Release notes v0.3.0</a> · <a href="#start-here">Quick start</a> · <a href="CHANGELOG.md">Changelog</a></p>
<p><a href="https://github.com/SeanShaffer88/ListPad/releases/tag/v0.3.0"><img src="https://img.shields.io/github/v/release/SeanShaffer88/ListPad" alt="Latest release"></a>
<a href="#start-here"><img src="https://img.shields.io/badge/platform-Windows%20x64-555555" alt="Supported target"></a>
<a href="LICENSE"><img src="https://img.shields.io/github/license/SeanShaffer88/ListPad" alt="MIT license"></a>
<a href="https://github.com/SeanShaffer88/ListPad/releases"><img src="https://img.shields.io/github/downloads/SeanShaffer88/ListPad/total?label=asset%20downloads" alt="Release asset downloads"></a>
<a href="https://github.com/SeanShaffer88/ListPad/actions/workflows/ci.yml"><img src="https://github.com/SeanShaffer88/ListPad/actions/workflows/ci.yml/badge.svg?branch=main" alt="CI on main"></a></p>
<p>Quick guides: <a href="#start-here">English</a> · <a href="docs/i18n/README.es.md">Español</a> · <a href="docs/i18n/README.fr.md">Français</a> · <a href="docs/i18n/README.de.md">Deutsch</a> · <a href="docs/i18n/README.it.md">Italiano</a> · <a href="docs/i18n/README.pt-BR.md">Português (Brasil)</a> · <a href="docs/i18n/README.pl.md">Polski</a> · <a href="docs/i18n/README.ja.md">日本語</a> · <a href="docs/i18n/README.zh-Hans.md">简体中文</a></p>
<p><sub>Localized quick guides are machine-assisted and pending native-language review; they do not imply app-interface localization.</sub></p>
</div>

Make and organize lists on Windows, with categories, due dates, and offline storage.

**On this page:** [Start here](#start-here) · [Guide](#help-and-reference)

## Start here

Choose the Windows installer or the PortableApps edition. Create a list and add your first item.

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
- Tag lists and items with free-form tags. Pick a tag in the navigation pane to filter by it.
- Search list titles, item text, and tags as you type. Search also reaches archived lists, and it combines with the category, tag, and state filters. Tick "Include archived" to see archived lists in the normal view too.
- Switch between List view and Grid view.
- Archive a list instead of deleting it. Find it later in Archived.
- Hide a list to keep it out of the way. The eye toggle in the top bar shows hidden lists again (dimmed, with a HIDDEN chip). Hidden lists stay out of views, filters, and search while hidden.
- Expand or collapse every card at once with the buttons above the list of lists, or use a card's own chevron.
- Read mode in the detail pane renders item text formatted and read-only: `#` headings, `**bold**`, `*italic*`, `++underline++`, and `•` bullets.
- Save any list as a template, and make a new list from a template in one action. Templates live in the navigation pane.
- Export one list to Markdown, CSV, or HTML from the detail pane. Import a Markdown or CSV file as a new list from the navigation pane.
- Export and import the database file from the navigation pane.
- Back up everything to one ZIP file, and restore from it, from the navigation pane.
- Automatic backup (Settings, off by default): one ZIP backup per day to a folder you pick. Only the newest 7 automatic backups are kept; manual backups are never deleted.

## Backup format

A backup is a ZIP with one file in it, `backup.json`. The JSON has an `app` marker (`"ListPad"`), a `schemaVersion` (currently 2), a `checksum` (SHA-256 of the snapshot), the export time, and the full state: `categories`, `lists` (each with its `items` and tags), `templates`, and `settings`. Restore replaces all current lists, categories, and templates with the backup. The file is fully checked — marker, schema version, shape, and checksum — before anything changes, so a bad, foreign, or changed file is refused and your data is left alone. Backups from older versions (schema 1) still restore.

## Look

Three themes, picked in Settings and kept for the next start: Charcoal Crimson (the default, modeled on Leafpad's cards: window `#232323`, panels `#2B2B2B`, cards `#333333`, text `#E8E8E8`, accent crimson `#DC2645`), Light, and High Contrast. Each list is a rounded card with a pin mark when pinned, a date and time row, a category chip in the category's own color, and a short preview of its first items. Buttons are quiet; crimson is kept for the one main action in a view. The layout is three panes: navigation, list of lists, and list detail. Controls carry screen-reader names and help text.

## Keys

- `Ctrl+N` — new list
- `Ctrl+Shift+N` — new category
- `Ctrl+F` — focus search
- `Ctrl+G` — toggle List/Grid view
- `Ctrl+Up` / `Ctrl+Down` — move the selected item
- `Delete` — delete the selected list, after confirmation
- `Tab` / `Shift+Tab` — move through the controls in order
- Drag items to reorder, or use the up/down buttons on an item.

## Data

All data is local. The database is at `%LOCALAPPDATA%\ListPad\listpad.db` (SQLite, schema version 3; upgrades run as ordered migration steps, each in its own transaction, and the app writes a `listpad.db.pre-migration-v{n}.bak` safety copy before it migrates an old database). Settings are in `settings.json` next to it, with a `schema_version`. The app saves as you work. Portable builds (the .paf.exe) carry a `portable.txt` next to the exe: data then lives in a `Data` folder with the program, never in `%LOCALAPPDATA%`.

## Status — honest notes

- Core logic and data layer: tested on Linux with SQLite. Tests pass.
- WPF compile: **Verified** — since v0.1.0 the `ci.yml` workflow builds the full solution and runs tests on `windows-latest`, and it is green.
- Windows runtime (the app actually running on a PC): launch and the main window were field-verified on v0.1.1 from SEAN's screenshot on 2026-12-02. The v0.1.2 charcoal + crimson look is **Unverified** until he runs it.
- v0.1.3 features (hide lists, expand/collapse all, read mode, ZIP backup/restore): Core logic, the schema v2 migration, and the backup round-trip are covered by the test suite. The WPF wiring and the rendered look are **Unverified** until the Windows CI gate and a real run.
- v0.2.0 features (migration framework with a failure test, backup checksum, tags, combined search/filter, per-list export/import, automatic backup, templates, light and high-contrast themes, keyboard flow): Core logic is covered by the test suite, including theme token parity and XAML integrity checks. The WPF wiring, the rendered themes, and a real Windows launch are **Unverified** until the Windows CI gate and a real run.
- v0.2.1 field fixes (dialog action buttons cut off by fixed heights, drop-down text invisible on the default white template, template buttons live with no selection, Settings folder field state): the guards and the XAML patterns are covered by the test suite. The rendered fix on a real Windows run is **Unverified**.
- Desk redesign Phase 0 (data safety, on an unmerged branch): atomic writes, one-transaction restore with the backup's own dates, frozen-format checks for old backups with genuine old-format fixture files in the test suite, snapshot safety copies, newer-database refusal, staged database import, safe backup publishing, the Delete-key focus fix, and the move to .NET 10 LTS. Core tests cover each point. Windows startup, memory, and screen run are **Unverified**.
- Installing the .paf.exe through the PortableApps.com Platform: **Unverified**.
- Release shape: tag-only via `release.yml` — `ListPad-v{VERSION}-x64-Setup.exe` (CrimsonInstall) + `ListPadPortable_{VERSION}.0.paf.exe` + `SHA256SUMS.txt`. See DECISIONS.md.
- Startup time and memory targets from the brief are **Unverified** until measured on Windows.

</details>

<details>
<summary>Build, tests and automation</summary>

## Build

You need Windows and the .NET 10 SDK (or Visual Studio 2026).

```powershell
dotnet build ListPad.sln -c Release
dotnet test tests/ListPad.Tests/ListPad.Tests.csproj -c Release
dotnet publish src/ListPad/ListPad.csproj -c Release -r win-x64 --self-contained true
```

The app project publishes as a self-contained single-file `win-x64` executable.

</details>

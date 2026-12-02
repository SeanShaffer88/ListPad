# Changelog

## [Unreleased]

## [0.1.1] - 2026-12-02

- CrimsonInstall Setup.exe installer added (`ListPad-v0.1.1-x64-Setup.exe`).
- Portable mode: a `portable.txt` next to the exe keeps data in a `Data` folder beside it (or the PortableApps.com `Data` folder in the PAF layout) instead of `%LOCALAPPDATA%`.
- PortableApps.com Format asset added (`ListPadPortable_0.1.1.0.paf.exe`).
- Release now ships Setup.exe + Portable.zip + .paf.exe + SHA256SUMS.txt.

## [0.1.0] - 2026-12-02

- First local build.
- Three-pane WPF shell with VS Code Dark Modern theme.
- Lists and checkable items with due date and priority.
- Categories with names and colors, pinning, archive, smart filters, and live search.
- List/Grid view toggle, keyboard shortcuts, drag-and-drop reorder with Move Up/Down fallback.
- Local SQLite storage, JSON settings with schema_version, and database export/import.

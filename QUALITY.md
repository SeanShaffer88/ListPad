# Quality

Honest status for v0.2.0. No scores without evidence.

- Core build (Linux, .NET SDK 10 with roll-forward to run net9.0 targets): Pass.
- Test gate (xUnit console runner, Release): Pass. Failures, if any in future runs, are fixed before reporting.
- v0.2.0 coverage: the migration framework (a real v1 database and a real v2 database upgrade with data intact; a failing step leaves the database at the old version with its data untouched; the pre-migration safety copy is written), backup schema 2 (round-trip with tags and templates, a tampered backup refused by checksum before any data changes, a future schema refused, a bad backup refused), tags (round-trip through SQLite, tag filter on lists and items), the combined filter (category + tag + text together, search reaching archived lists), per-list Markdown/CSV/HTML export and Markdown/CSV import round-trips, automatic backup (once per day, prune bound kept, manual backups untouched, off by default), templates (save and create, items start unchecked), the read-mode formatter, hide/show and expand/collapse at the ViewModel level, the keyboard move operation, settings round-trip with the new fields, a clean-profile startup sequence at the Core level, and XAML integrity (theme dictionaries share one token key set with no duplicates, no TwoWay binding to a read-only property, all XAML parses).
- WPF build: Unverified on this machine — WPF cannot build on Linux. Covered by `ci.yml` on windows-latest (full solution build + tests).
- Windows runtime (GUI, drag-and-drop, dialogs, shortcuts, theme swap, rendered themes): Unverified. No launch smoke check ran on a Windows machine for v0.2.0; the staged startup log (`run.log`) and the Core-level startup sequence are the local stand-ins.
- Performance targets (startup under 2 s, under 150 MB RAM): Unverified.
- Themes: the three dictionaries define the same token keys (test-enforced), and views bind tokens with DynamicResource only. The rendered look on Windows is Unverified until a real run.

# Quality

Honest status for v0.1.3. No scores without evidence.

- Core build (Linux, .NET SDK 10 with roll-forward to run net9.0 targets): Pass.
- Test gate (xUnit console runner, Release): Pass. Failures, if any in future runs, are fixed before reporting.
- v0.1.3 coverage: the schema v1→v2 migration (a real v1 database upgrades, keeps its data, and gains `IsHidden`), hidden-list filtering and search exclusion, the read-mode text formatter, the ZIP backup round-trip and bad-backup rejection, and the new ViewModel commands are all covered by tests.
- WPF build: Unverified — WPF cannot build on Linux. Covered by `ci.yml` on windows-latest (green for the full solution since v0.1.0 per README).
- Windows runtime (GUI, drag-and-drop, dialogs, shortcuts): Unverified. The v0.1.3 shell wiring (eye toggle, expand/collapse buttons, Read mode rendering, backup/restore dialogs) is Unverified until CI and a real run.
- Performance targets (startup under 2 s, under 150 MB RAM): Unverified.
- Theme: colors in `ThemeCharcoalCrimson.xaml` match the charcoal + crimson palette in DECISIONS.md (decision 10) by inspection; no `#569CD6` remains in the shell. New v0.1.3 controls reuse the existing theme styles only. The rendered look on Windows is Unverified until SEAN runs it.

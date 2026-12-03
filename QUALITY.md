# Quality

Honest status for v0.1.0. No scores without evidence.

- Core build (Linux, .NET SDK 10 with roll-forward to run net9.0 targets): Pass.
- Test gate (xUnit console runner, Release): Pass. Failures, if any in future runs, are fixed before reporting.
- WPF build: Unverified — WPF cannot build on Linux. Covered by `ci.yml` on windows-latest, not yet observed green.
- Windows runtime (GUI, drag-and-drop, dialogs, shortcuts): Unverified.
- Performance targets (startup under 2 s, under 150 MB RAM): Unverified.
- Theme: colors in `ThemeCharcoalCrimson.xaml` match the charcoal + crimson palette in DECISIONS.md (decision 10) by inspection; no `#569CD6` remains in the shell. The rendered look on Windows is Unverified until SEAN runs v0.1.2.

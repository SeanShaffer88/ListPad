# Genuine backup fixtures

These files are inert test data. No real user data is in them.

- `backup-v2.json` — the exact `backup.json` bytes written by the
  v0.2.1 `BackupService.ExportAsync` code itself (schema 2, with
  checksum, tags, and one template), before the desk redesign touched
  the models. Tests wrap it in a ZIP in memory. It guards the
  frozen-DTO rule: if a future model change breaks the v2 checksum,
  the fixture test fails.
- `backup-v1.json` — the same content in the v0.1.3-era shape:
  schema 1, no checksum, no templates, no tags. Schema 1 restores as
  legacy/unverified (no checksum exists to check).

Both hold one category ("Home"), one pinned list ("Packing") with two
items (one checked, one with a due date), and — v2 only — one template.
They were generated with a throwaway harness against a temporary
database on 2026-12-13, then committed. Do not regenerate them from a
newer build; their value is that an old build wrote them.

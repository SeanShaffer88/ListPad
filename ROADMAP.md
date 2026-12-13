# ListPad roadmap

## Available now

Version 0.2.0 adds tags, templates, per-list export and import, automatic daily backup, backup checksums, a formal migration framework, light and high-contrast themes, and a full keyboard flow. It is available as a Windows installer and a PortableApps package.

## In progress (unmerged)

The desk redesign (draft PRs only, nothing shipped): Phase 0 data safety and the .NET 10 move are built and gated on their branch. Later phases add the desk layout, Inbox and Due views, linked checklists, and runs/Undo/safe restore. Each phase lands as its own draft PR for review.

## Next

- Desk redesign Phases 0–4 are complete in stacked draft PRs (data safety; the desk; capture/Due/views; linked checklists; new runs, Undo, safe restore). Nothing is merged. Open gates before any ship decision: the CI workflow SDK files must land via the upload page so Windows CI can build the net10.0 solution, and the Windows field checks listed in QUALITY.md (rendered desk, screen reader, network-denied run, startup/idle measurements) are Unverified.
 checks

- Try the new themes, the Settings dialog, and the tag filter in the Windows app. Check keyboard access and larger text.
- Test backup and restore through the app. A changed or corrupt ZIP must be refused by its checksum, and the app must say clearly when a restore will replace existing lists.
- Install through the PortableApps platform and move the folder. Confirm that lists and settings move with it.

See [the guide](README.md#help-and-reference) and [quality notes](QUALITY.md).

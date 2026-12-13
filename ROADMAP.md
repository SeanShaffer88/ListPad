# ListPad roadmap

## Available now

Version 0.2.0 adds tags, templates, per-list export and import, automatic daily backup, backup checksums, a formal migration framework, light and high-contrast themes, and a full keyboard flow. It is available as a Windows installer and a PortableApps package.

Version 0.3.0 adds the desk layout, quick capture with an Inbox, a Due view, saved views, linked checklists, new runs, Undo, and safe restore. It runs on .NET 10 LTS. Every save is atomic. It is available as a Windows installer and a PortableApps package.

## Next

- The Windows field checks listed in QUALITY.md (rendered desk, screen reader, network-denied run, startup/idle measurements) are Unverified. Windows CI builds the net10.0 solution and runs the full test suite green.
 checks

- Try the new themes, the Settings dialog, and the tag filter in the Windows app. Check keyboard access and larger text.
- Test backup and restore through the app. A changed or corrupt ZIP must be refused by its checksum, and the app must say clearly when a restore will replace existing lists.
- Install through the PortableApps platform and move the folder. Confirm that lists and settings move with it.

See [the guide](README.md#help-and-reference) and [quality notes](QUALITY.md).

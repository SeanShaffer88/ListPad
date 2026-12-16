# ListPad — Project Manifest

- Prompt in force: Elite Software Master Prompt v1.1; Adaptive Engineering Contract V4.0.
- Tier: t1b (see `.project-tier`).
- Purpose: Offline Windows list manager inspired by leafpad, charcoal + crimson theme modeled on Leafpad's cards.
- Build: `dotnet build ListPad.sln -c Release` (Windows for the full solution).
- Gate: Core + Tests build/test. On this Linux VM, `dotnet test` (vstest) cannot connect to its testhost — build Release, then run the xUnit console runner with `DOTNET_ROLL_FORWARD=LatestMajor`. Windows CI is the full-solution gate.
- Frozen foundation: `src/ListPad.Core` holds all logic and ViewModels; the WPF project is views only.
- Special rules: No new NuGet deps beyond DECISIONS.md without approval. No network, telemetry, or accounts. Tag-only releases via `release.yml`; packaging (CrimsonInstall Setup + PAF only, no Portable.zip) lives in `packaging/` (see DECISIONS.md).
- Known limitations: `docs` in README.md (Unverified notes). Decision log: DECISIONS.md. Quality: QUALITY.md.

<!-- toolbox-contract:begin -->
## Toolbox handoff

Use the [shared Toolbox guide](https://github.com/SeanShaffer88/aitools/blob/main/docs/LOCAL-TOOLBOX.md) before planning a build, test, package check, or release check. Use the project's own instructions and pinned tool versions first.

- On a configured Windows workbench, run the local Toolbox status check and use the relevant Headroom preflight before a large job. For GateRunner, preview the project gate, review its commands and checkout, then run the reviewed gate. Without the workbench, use the same repository-native commands and report which Toolbox checks were not run.
- Delegate only named, reviewed checks. Pass the checkout and revision, the files or fixture, the expected result, and the evidence to return. Use Toolbox handoff for supported offline evidence checks. Do not give another worker release, publish, credential, or cleanup authority through a handoff.
- Reuse PublishPilot for release-file verification, PortableProfiles for portable launcher checks, and the project's documented tools for native tests. A helper result is evidence for that check only; it cannot waive any required project or release gate.
<!-- toolbox-contract:end -->

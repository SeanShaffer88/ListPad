# ListPad — Project Manifest

- Prompt in force: Elite Software Master Prompt v1.1; Adaptive Engineering Contract V4.0.
- Tier: t1b (see `.project-tier`).
- Purpose: Offline Windows list manager inspired by leafpad, charcoal + crimson theme modeled on Leafpad's cards.
- Build: `dotnet build ListPad.sln -c Release` (Windows for the full solution).
- Gate: Core + Tests build/test. On this Linux VM, `dotnet test` (vstest) cannot connect to its testhost — build Release, then run the xUnit console runner with `DOTNET_ROLL_FORWARD=LatestMajor`. Windows CI is the full-solution gate.
- Frozen foundation: `src/ListPad.Core` holds all logic and ViewModels; the WPF project is views only.
- Special rules: No new NuGet deps beyond DECISIONS.md without approval. No network, telemetry, or accounts. Tag-only releases via `release.yml`; packaging (CrimsonInstall Setup + PAF only, no Portable.zip) lives in `packaging/` (see DECISIONS.md).
- Known limitations: `docs` in README.md (Unverified notes). Decision log: DECISIONS.md. Quality: QUALITY.md.

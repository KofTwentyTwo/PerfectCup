# PerfectCup

A KofTwentyTwo Windows desktop app (WinUI 3, .NET 10) built on the KofTwentyTwo AppKit
packages, following the KofTwentyTwo standards (git.kof22.com/KofTwentyTwo/standards) and
its Windows desktop reference architecture. All CI/CD runs exclusively on Gitea
(`.gitea/workflows/build.yaml` and `.gitea/workflows/release.yaml`), with the public Gitea
repository push-mirrored read-only to GitHub. Monitors and controls Ember Bluetooth LE
coffee mugs with a Windows system tray badge + quick-control flyout and a full device
state and raw GATT debugging window.

## Commands

```powershell
dotnet restore PerfectCup.Windows.slnx -p:Platform=x64 --locked-mode
dotnet build PerfectCup.Windows.slnx -p:Platform=x64 -warnaserror
dotnet test PerfectCup.Windows.slnx -p:Platform=x64 --no-build --filter "FullyQualifiedName!~UiTests" --settings coverage.runsettings --collect:"XPlat Code Coverage" --results-directory TestResults
./build/Assert-Coverage.ps1 -ResultsDirectory TestResults -Packages PerfectCup.Windows.Core,perfectcup-windows
dotnet test tests/PerfectCup.Windows.Core.Tests --filter Category=Fuzz
dotnet test tests/PerfectCup.Windows.UiTests --no-build      # launches the app on the desktop
dotnet format PerfectCup.Windows.slnx --verify-no-changes --severity warn --no-restore
```

## Rules

- GitHub Flow: topic branch `<type>/<desc>` -> PR to `main` -> squash merge. Conventional
  Commit titles, `git commit -S -s` (signature and DCO). Agents never merge, tag, release,
  or change repository settings.
- `src/PerfectCup.Windows` holds WinUI views, `WinRtEmberBluetoothTransport`, and
  `TrayIconManager`/`TrayFlyoutWindow` plumbing only. All Ember BLE protocol parsing,
  models, settings, simulated transport, and `EmberMugController` live in
  `src/PerfectCup.Windows.Core`, held to 100% line coverage. Shell features (splash, About,
  log window, updates, theme, crash net) come from AppKit; do not re-implement them here.
- Zero warnings. Kingsrook style (`.editorconfig`): 3-space indent, Allman braces, `if(`,
  LF, three blank lines between members, a `///` header comment on every type and method,
  SPDX header on every file, one type per file.
- Package versions only in `Directory.Packages.props`; commit regenerated
  `packages.lock.json` files; CI restores in locked mode.
- Never log raw DSK/UDSK tokens or emit them unredacted in exported JSON snapshots.
- Attack-surface changes update `docs/security/threat-model.md` and `docs/security/fuzzing.md`;
  expensive-to-reverse decisions get an ADR in `docs/adr/`.
- The app id `perfectcup-windows` names the data folder, logs, credentials, and Velopack
  package; never change it after the first release.
- Significant AI contributions include a model-naming Co-Authored-By trailer and PR disclosure (K22-AGENT-40 / K22-AI-02).

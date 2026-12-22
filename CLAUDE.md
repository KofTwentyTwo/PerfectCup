# PerfectCup

Cross-platform Ember Bluetooth LE smart mug monitor and controller for **Windows** (WinUI 3, .NET 10), **macOS** (Swift 6, SwiftUI menu bar + dashboard), and **iPhone & iPad** (Swift 6, SwiftUI universal app). Follows [KofTwentyTwo standards](https://git.kof22.com/KofTwentyTwo/standards). All CI/CD runs exclusively on Gitea (`.gitea/workflows/build.yaml` and `.gitea/workflows/release.yaml`), with the public Gitea repository push-mirrored read-only to GitHub.

## Repository Layout

- `windows/` — Windows desktop app (`PerfectCup.Windows`), 100%-covered Core library (`PerfectCup.Windows.Core`), standalone CLI (`PerfectCup.Windows.Cli`), xUnit/fuzz/UI tests, and PowerShell build scripts.
- `apple/` — Shared Swift 6 SwiftPM package (`PerfectCupCore` + `PerfectCupUI` + `PerfectCupCoreTests` with 3,000-case BLE fuzz suite) for macOS 14+ and iOS 17+.
- `macos/` — Native macOS menu bar + dashboard executable (`PerfectCupMac`) depending on `../apple`, plus `macos/scripts/mac-package.sh`.
- `ios/` — Universal iPhone & iPad Xcode project (`ios/PerfectCup.xcodeproj`) linking `../apple`, plus `ios/scripts/ios-archive.sh`.
- `shared/` — Canonical Ember BLE protocol test vectors (`shared/protocol/ember-vectors.json`) and shared brand assets (`shared/brand/`).
- `bucket/` — Root Scoop bucket manifests (`perfectcup-windows.json`, `perfectcup-windows-cli.json`).
- `tools/` — Cross-platform release/packaging scripts (including `New-HomebrewCask.ps1`).

## Commands

### Windows
```powershell
Push-Location windows
dotnet restore PerfectCup.Windows.slnx -p:Platform=x64 --locked-mode
dotnet build PerfectCup.Windows.slnx -p:Platform=x64 -warnaserror --no-restore
dotnet build src/PerfectCup.Windows/PerfectCup.Windows.csproj -p:Platform=x64 -warnaserror --no-restore
$env:Platform = 'x64'; dotnet format PerfectCup.Windows.slnx --verify-no-changes --severity warn --no-restore; Remove-Item Env:Platform
dotnet test tests/PerfectCup.Windows.Core.Tests --no-build --settings coverage.runsettings --collect:"XPlat Code Coverage" --results-directory TestResults
dotnet test tests/PerfectCup.Windows.Cli.Tests --no-build --settings coverage.runsettings --collect:"XPlat Code Coverage" --results-directory TestResults
pwsh -NoProfile -File ./build/Assert-Coverage.ps1 -ResultsDirectory TestResults -Packages PerfectCup.Windows.Core,perfectcup-windows
dotnet test tests/PerfectCup.Windows.Core.Tests --no-build --filter Category=Fuzz
Pop-Location
```

### Apple (macOS & iOS on Apple silicon)
```sh
(cd apple && swift test)
(cd macos && swift test)
bash macos/scripts/mac-package.sh build
xcodebuild -project ios/PerfectCup.xcodeproj -scheme PerfectCup -configuration Debug -destination 'generic/platform=iOS Simulator' CODE_SIGNING_ALLOWED=NO build
```

## Rules

- GitHub Flow on Gitea (`git.kof22.com`): topic branch `<type>/<desc>` -> PR to `main` -> squash merge. Conventional Commit titles, `git commit -S -s` (signature and DCO). Agents never merge, tag, release, or change repository settings.
- Keep `windows/src/PerfectCup.Windows.Core` and `windows/src/PerfectCup.Windows.Cli` at **100% line coverage** and zero warnings.
- Keep `apple/Sources/PerfectCupCore` in lockstep with `windows/src/PerfectCup.Windows.Core` and `shared/protocol/ember-vectors.json`.
- Never log raw DSK/UDSK tokens or emit them unredacted in exported JSON snapshots on any platform.
- Preserve Windows App ID `perfectcup-windows` so existing Windows installations keep `%LOCALAPPDATA%\perfectcup-windows` and Velopack upgrades.
- Significant AI contributions include a model-naming `Co-Authored-By` trailer and PR disclosure (K22-AGENT-40 / K22-AI-02).

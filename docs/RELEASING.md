# Releasing PerfectCup

Releases follow the [KofTwentyTwo release standard](https://git.kof22.com/KofTwentyTwo/standards/src/branch/main/standards/releases.md) and run **exclusively on Gitea Actions** (`git.kof22.com`) via [`.gitea/workflows/release.yaml`](../.gitea/workflows/release.yaml) and [`.gitea/scripts/Release.ps1`](../.gitea/scripts/Release.ps1). The public Gitea repository (`KofTwentyTwo/PerfectCup`) is push-mirrored read-only to GitHub (`https://github.com/KofTwentyTwo/PerfectCup`).

## Automated CI/CD Gates

- **Push CI (`.gitea/workflows/build.yaml`)**:
  - **Windows (`kof-windows-amd64`)**: Locked restore, zero-warning build, `dotnet format --verify-no-changes`, 100% line coverage on `PerfectCup.Windows.Core` and `perfectcup-windows`, 3,000-case BLE fuzz suite, pinned `PSScriptAnalyzer 1.25.0`, and pinned `Pester 5.7.1`.
  - **Apple (`kof-macos-arm64` on Grogu)**: `(cd apple && swift test)` (unit + canonical `shared/protocol/ember-vectors.json` + 3,000-case BLE fuzz suite), `(cd macos && swift test)` (menu bar + full-parity `perfectcup` CLI tests), `macos/scripts/mac-package.sh build`, and universal iOS/iPadOS Simulator build (`xcodebuild` with `SWIFT_TREAT_WARNINGS_AS_ERRORS=YES`).
  - **Security & Lint**: Shared `ci-workflows/security.yaml` (with SBOM) and `ci-workflows/lint.yaml` (YAML + JSON validation).

- **Atomic Tag Release (`.gitea/workflows/release.yaml` on `v*`)**:
  1. Re-runs `lint` and `security` gates.
  2. **`release-windows` (`kof-windows-amd64`)**: Runs `Release.ps1 -DraftOnly` — fails closed via `windows/build/Assert-ReleaseSigning.ps1`, re-runs all Windows gates in Release mode, Authenticode-signs the 7 owned binaries via Azure Artifact Signing, packs Velopack `Setup.exe`, per-user `.msi`, Portable ZIP, update package, update feed, and CLI ZIP, verifies every signature with `signtool verify /pa /all /v`, generates per-artifact CycloneDX 1.6 SBOMs, writes `SHA256SUMS`, and stages everything in a **draft** Gitea release.
  3. **`release-apple` (`kof-macos-arm64`)**: Runs Apple Core + macOS + CLI Swift tests, builds `PerfectCup.app` (with `AppIcon.icns` and bundled `perfectcup` CLI), packages `PerfectCup-<ver>-macos-arm64.dmg` + `PerfectCup-<ver>-cli-macos-arm64.tar.gz`, archives `ios/PerfectCup.xcodeproj`, and attaches the DMG, CLI tarball, and `SHA256SUMS-macos` to the **same draft release**.
  4. **`publish-release` (`kof-windows-amd64`)**: Runs `Release.ps1 -PublishDraft` — verifies both Windows and Apple assets exist on the draft, flips `draft = false` atomically once, and on stable tags opens a Gitea PR updating root `bucket/*.json` for Scoop (plus Chocolatey `.nuspec`/`.nupkg`).

## Versioning & Channels

| Tag | Version | Release Type | Windows Velopack Channel | Windows App ID |
| --- | --- | --- | --- | --- |
| `v0.5.0` | `0.5.0` | Stable | `stable` | `perfectcup-windows` |
| `v0.5.0-beta.1` | `0.5.0-beta.1` | Prerelease | `dev` | `perfectcup-windows-dev` |

Keep `windows/Directory.Build.props` (`VersionPrefix`), `apple/Store/Version.xcconfig` (`MARKETING_VERSION`), `macos/Resources/Info.plist` (`CFBundleShortVersionString`), and `macos/Sources/PerfectCupCliCore/PerfectCupCliApp.swift` (`cliVersion`) synchronized before tagging.

## Publishing Channels (Unda22 Parity)

1. **Gitea Releases** (`https://git.kof22.com/KofTwentyTwo/PerfectCup/releases`): Canonical atomic signed Windows, macOS (app + CLI), SBOM, and checksum artifacts.
2. **GitHub Read-Only Push Mirror** (`https://github.com/KofTwentyTwo/PerfectCup`): Automatically synced from Gitea.
3. **Scoop & Chocolatey (Windows)**: Root `bucket/perfectcup-windows.json` and `bucket/perfectcup-windows-cli.json` updated via automated PR on stable tags.
4. **Homebrew Cask (macOS)**: Generate `Casks/perfectcup.rb` (includes `app "PerfectCup.app"` and `binary "#{appdir}/PerfectCup.app/Contents/Helpers/perfectcup"`) with `./tools/New-HomebrewCask.ps1 -Version <ver> -Sha256 <dmg-sha256>` and open a PR against `KofTwentyTwo/homebrew-tap`.
5. **Apple TestFlight / App Store Connect (iPhone & iPad)**: Run `APPLE_TEAM_ID=<TEAM_ID> IOS_UPLOAD_TESTFLIGHT=1 bash ios/scripts/ios-archive.sh <ver> <build>` on Grogu (`com.kof22.perfectcup.mobile`).
6. **Kof22 Website (`Website-Content`)**: Publish/update `projects/perfectcup/project.md` (draft ready in `docs/publishing/website-project.md`).
7. **KofTwentyTwo Standards**: Register `PerfectCup` in `KofTwentyTwo/standards/MAINTAINERS.md` and record the Gitea-only CI/CD forge exception (`EX-0024`).

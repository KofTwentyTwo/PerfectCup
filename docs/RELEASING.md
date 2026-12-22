# Releasing PerfectCup

Releases follow the [KofTwentyTwo release standard](https://git.kof22.com/KofTwentyTwo/standards/src/branch/main/standards/releases.md) and run **exclusively on Gitea Actions** (`git.kof22.com`) via [`.gitea/workflows/release.yaml`](../.gitea/workflows/release.yaml) and [`.gitea/scripts/Release.ps1`](../.gitea/scripts/Release.ps1). The public Gitea repository (`KofTwentyTwo/PerfectCup`) is push-mirrored read-only to GitHub (`https://github.com/KofTwentyTwo/PerfectCup`).

## Automated CI/CD Gates

- **Push CI (`.gitea/workflows/build.yaml`)**:
  - **Windows (`kof-windows-amd64`)**: Locked restore, zero-warning build, `dotnet format --verify-no-changes`, 100% line coverage on `PerfectCup.Windows.Core` and `perfectcup-windows`, 3,000-case BLE fuzz suite, pinned `PSScriptAnalyzer 1.25.0`, and pinned `Pester 5.7.1`.
  - **Apple (`kof-macos-arm64` on Grogu)**: `(cd apple && swift test)` (unit + shared vector + 3,000-case BLE fuzz suite), `(cd macos && swift test)`, `macos/scripts/mac-package.sh build`, and universal iOS/iPadOS Simulator build (`xcodebuild` with `SWIFT_TREAT_WARNINGS_AS_ERRORS=YES`).
  - **Security & Lint**: Shared `ci-workflows/security.yaml` (with SBOM) and `ci-workflows/lint.yaml` (YAML + JSON validation).

- **Tag Release (`.gitea/workflows/release.yaml` on `v*`)**:
  1. Re-runs `lint` and `security` gates.
  2. **Windows (`release` on `kof-windows-amd64`)**: Fails closed via `windows/build/Assert-ReleaseSigning.ps1`, re-runs all Windows gates in Release mode, Authenticode-signs the 7 owned binaries via Azure Artifact Signing, packs Velopack `Setup.exe`, per-user `.msi`, Portable ZIP, update package, update feed, and CLI ZIP, verifies every signature with `signtool verify /pa /all /v`, generates per-artifact CycloneDX 1.6 SBOMs, writes `SHA256SUMS`, publishes the Gitea release, and on stable tags opens a Gitea PR updating root `bucket/*.json` for Scoop (plus Chocolatey `.nuspec`/`.nupkg`).
  3. **Apple (`release-apple` on `kof-macos-arm64`)**: Runs Apple Swift tests, builds the release `PerfectCup.app` and `PerfectCup-<ver>-macos-arm64.dmg`, archives `ios/PerfectCup.xcodeproj`, and attaches the macOS DMG + `SHA256SUMS-macos` to the same Gitea release.

## Versioning & Channels

| Tag | Version | Release Type | Windows Velopack Channel | Windows App ID |
| --- | --- | --- | --- | --- |
| `v0.4.0` | `0.4.0` | Stable | `stable` | `perfectcup-windows` |
| `v0.4.0-beta.1` | `0.4.0-beta.1` | Prerelease | `dev` | `perfectcup-windows-dev` |

Keep `windows/Directory.Build.props` (`VersionPrefix`), `apple/Store/Version.xcconfig` (`MARKETING_VERSION`), and `macos/Resources/Info.plist` (`CFBundleShortVersionString`) synchronized before tagging.

## Publishing Channels (Unda22 Parity)

1. **Gitea Releases** (`https://git.kof22.com/KofTwentyTwo/PerfectCup/releases`): Canonical signed Windows, macOS, SBOM, and checksum artifacts.
2. **GitHub Read-Only Push Mirror** (`https://github.com/KofTwentyTwo/PerfectCup`): Automatically synced from Gitea.
3. **Scoop & Chocolatey (Windows)**: Root `bucket/perfectcup-windows.json` and `bucket/perfectcup-windows-cli.json` updated via automated PR on stable tags.
4. **Homebrew Cask (macOS)**: Generate `Casks/perfectcup.rb` with `./tools/New-HomebrewCask.ps1 -Version <ver> -Sha256 <dmg-sha256>` and open a PR against `KofTwentyTwo/homebrew-tap`.
5. **Apple TestFlight / App Store Connect (iPhone & iPad)**: Run `APPLE_TEAM_ID=<TEAM_ID> bash ios/scripts/ios-archive.sh <ver> <build>` on Grogu, verify the signed IPA and privacy report, and upload to TestFlight (`com.kof22.perfectcup.mobile`).
6. **Kof22 Website (`Website-Content`)**: Publish/update `projects/perfectcup/project.md` (draft ready in `docs/publishing/website-project.md`).
7. **KofTwentyTwo Standards**: Register `PerfectCup` in `KofTwentyTwo/standards/MAINTAINERS.md` and record the Gitea-only CI/CD forge exception.

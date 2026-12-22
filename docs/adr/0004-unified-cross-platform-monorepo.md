# ADR-0004: Unified Cross-Platform Monorepo for Windows, macOS, and iOS/iPadOS

- **Date:** 2026-12-22
- **Status:** Accepted

## Context

PerfectCup previously existed across two separate repositories:
1. `KofTwentyTwo/PerfectCup.Windows` (public, C# / .NET 10 / WinUI 3 / CLI, v0.3.1) — full multi-generation Ember BLE GATT protocol, Demo Mug, battery endurance tracking, 100% Core/CLI coverage, Azure Artifact Signing, Velopack, and Scoop/Chocolatey distribution.
2. `KofTwentyTwo/PerfectCup` (private, SwiftUI/Combine fork of MIT-licensed `EmberMate` v1.8.0) — basic macOS menu bar utility with open modernization issues (#1–#3).

Following the precedent set by `KofTwentyTwo/Unda22`, PerfectCup needs a single canonical public repository (`KofTwentyTwo/PerfectCup`) housing Windows, macOS, and universal iOS/iPadOS sub-projects with shared protocol fixtures, unified Gitea CI/CD, and multi-channel publishing.

## Decision

1. **Platform-at-the-base monorepo layout:**
   - `windows/` — preserves the complete `PerfectCup.Windows` git history, solution, 100%-covered Core/CLI, WinUI 3 desktop/tray app, and PowerShell build gates. Retains `perfectcup-windows` AppId so existing installations preserve `%LOCALAPPDATA%\perfectcup-windows` and Velopack upgrades while pointing `RepositoryUrl` to `https://git.kof22.com/KofTwentyTwo/PerfectCup`.
   - `apple/` — clean Swift 6 (`@Observable`, strict concurrency, zero third-party packages) `PerfectCupCore` + `PerfectCupUI` library mirroring `PerfectCup.Windows.Core` feature-for-feature, verified with unit tests and a 3,000-case deterministic BLE parser fuzz suite.
   - `macos/` — native Apple silicon macOS 14+ menu bar + dashboard app (`com.kof22.PerfectCup`) depending on `../apple`, retaining the menu bar glanceability of legacy `PerfectCup`.
   - `ios/` — universal iPhone & iPad Xcode project (`com.kof22.perfectcup.mobile`, iOS/iPadOS 17+) linking `../apple` with adaptive compact/regular navigation and `PrivacyInfo.xcprivacy`.
   - `shared/` — canonical `shared/protocol/ember-vectors.json` test vectors and shared brand SVGs/icons.
   - `bucket/` — remains at repository root so `scoop bucket add perfectcup https://git.kof22.com/KofTwentyTwo/PerfectCup` works directly.
2. **Unified Gitea Actions CI/CD & Publishing:**
   - `.gitea/workflows/build.yaml` runs Windows (`kof-windows-amd64`), Apple (`kof-macos-arm64` on Grogu — `apple` tests, `macos` tests & `.app` bundle check, `ios` Simulator build), security/SBOM, and lint gates.
   - `.gitea/workflows/release.yaml` publishes signed Windows Velopack/MSI/Portable/CLI + CycloneDX SBOMs + Scoop bucket PR + Chocolatey packages, followed by macOS arm64 DMG + iOS archive attachment on the same `v*` Gitea release.
   - Additional channels mirror `Unda22`: GitHub read-only push mirror, Homebrew Cask (`KofTwentyTwo/homebrew-tap`), Apple TestFlight / App Store Connect (`com.kof22.perfectcup.mobile`), `Website-Content` (`kof22.com/projects/perfectcup`), and `KofTwentyTwo/standards/MAINTAINERS.md`.
3. **Repository Cutover:**
   - Rename/archive the legacy private `KofTwentyTwo/PerfectCup` to `KofTwentyTwo/PerfectCup-legacy` on Gitea & GitHub.
   - Publish this unified repository as public `KofTwentyTwo/PerfectCup` on Gitea with a read-only push mirror to `https://github.com/KofTwentyTwo/PerfectCup`.
   - Archive `KofTwentyTwo/PerfectCup.Windows` after migrating its README notice to point users to `KofTwentyTwo/PerfectCup`.

## Consequences

- Single source of truth for Windows, macOS, and iOS/iPadOS releases, issues, security advisories, and protocol specifications.
- Shared Apple Core eliminates duplication between macOS and iOS while solving legacy issues #1–#3 (crash safety, model/BLE separation, Swift 6 `@Observable` without Combine).
- Existing Windows users keep seamless settings and upgrade compatibility under `perfectcup-windows`.

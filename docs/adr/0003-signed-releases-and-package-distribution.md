# ADR-0003: Gitea-only CI/CD, signed Velopack + MSI releases, and self-hosted Scoop bucket

- **Date:** 2026-12-12
- **Status:** Accepted

## Context

PerfectCup ships both a WinUI 3 desktop/tray application (`PerfectCup.Windows.exe`) and a
single-file companion CLI (`perfectcup-windows.exe`). KofTwentyTwo hosts the canonical public
repository on self-hosted Gitea (`https://git.kof22.com/KofTwentyTwo/PerfectCup.Windows`)
with a read-only push mirror synced from Gitea to GitHub, and runs all CI/CD exclusively on
Gitea Actions (`KofTwentyTwo/ci-workflows` and native Windows runners).

## Decision

1. **Gitea-only CI/CD (`.gitea/workflows/`):** Remove `.github/workflows/` so GitHub Actions
   never runs on the read-only GitHub mirror. Run all build, format, 100% Core + CLI coverage,
   BLE parser fuzzing, PowerShell PSScriptAnalyzer/Pester, and YAML/JSON lint gates via
   `.gitea/workflows/build.yaml` calling `self:KofTwentyTwo/ci-workflows/.gitea/workflows/windows.yaml@v1`
   and `lint.yaml@v1` on `push` only.
2. **Signed Velopack + MSI releases on Gitea:** `.gitea/workflows/release.yaml` +
   `.gitea/scripts/Release.ps1` fail closed via `build/Assert-ReleaseSigning.ps1`, re-run every
   gate in Release mode, Authenticode-sign the 7 owned binaries via Azure Artifact Signing
   (verifying Microsoft Authenticode signatures on downloaded signing tools), pack signed
   `Setup.exe`, per-user `.msi`, portable ZIP, update packages, and single-file CLI ZIP via
   Velopack `1.2.161`, verify every shipped binary and installer with `signtool verify /pa /all /v`,
   and publish a draft-then-publish Gitea Release with `SHA256SUMS`.
3. **In-app Gitea updates (`GiteaUpdateService`):** Implement `KofTwentyTwo.AppKit.Updates.IUpdateService`
   over Velopack's built-in `GiteaSource` pointing anonymously at
   `https://git.kof22.com/KofTwentyTwo/PerfectCup.Windows`, matching `gclo` ADR-0009.
4. **Self-hosted Scoop bucket on Gitea:** On every stable tag, `Release.ps1` generates
   `bucket/perfectcup-windows.json` and `bucket/perfectcup-windows-cli.json` (plus Chocolatey
   packages) pointing at `https://git.kof22.com/KofTwentyTwo/PerfectCup.Windows/releases/download/v<ver>/...`
   and opens a Gitea pull request updating `bucket/` on `main`. No placeholder bucket manifests
   with fabricated hashes are committed before the first signed release.
5. **Standards exception:** Because CI/CD runs exclusively on Gitea rather than GitHub Actions,
   owner onboarding records a Gitea forge exception in `KofTwentyTwo/standards/exceptions/register.md`
   (parallel to `EX-0016`), backed by the portable Gitea CI gates above.

## Consequences

- Single canonical public home on `git.kof22.com` for source, CI/CD, signed releases, in-app
  updates, Scoop bucket, issues, comments, and support.
- Zero duplicate CI runs or divergent workflows on the read-only GitHub mirror.
- GitHub-specific controls (GitHub OIDC SLSA attestations, CodeQL, Dependabot) do not run on
  Gitea and are covered by the Gitea forge exception and local/Gitea gates (`dotnet format`,
  Roslyn/Meziantou analyzers with `TreatWarningsAsErrors`, `NuGetAudit`, 100% coverage, BLE
  fuzzing, PSScriptAnalyzer, Pester, and Authenticode verification).

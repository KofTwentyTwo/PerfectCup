# Package-manager distribution (Scoop, Chocolatey, and Homebrew)

Signed Windows Velopack `Setup.exe`, per-user `.msi`, Portable ZIP, standalone Windows CLI ZIP,
macOS arm64 `.dmg` (with bundled `perfectcup` CLI), and standalone macOS CLI `.tar.gz` archives
are published atomically on Gitea Releases (`https://git.kof22.com/KofTwentyTwo/PerfectCup/releases`).

## Scoop (Windows — self-hosted Gitea bucket)

This repository is its own Scoop bucket (`bucket/perfectcup-windows.json` for the desktop app
and `bucket/perfectcup-windows-cli.json` for the standalone CLI). On every **stable** release
(`vMAJOR.MINOR.PATCH`), [`.gitea/scripts/Release.ps1`](../.gitea/scripts/Release.ps1) invokes
[`windows/build/New-DistributionManifests.ps1`](../windows/build/New-DistributionManifests.ps1)
against the final signed archives, writes both manifests pointing at
`https://git.kof22.com/KofTwentyTwo/PerfectCup/releases/download/v<version>/...`
(with Gitea `checkver` and `autoupdate` keyed off `SHA256SUMS`), and opens a Gitea pull
request (`packaging/v<version>` → `main`).

```powershell
scoop bucket add perfectcup https://git.kof22.com/KofTwentyTwo/PerfectCup
scoop install perfectcup-windows       # Desktop app (adds Start Menu shortcut)
scoop install perfectcup-windows-cli   # Full-parity CLI (perfectcup-windows.exe on PATH)
```

> **Avoid mixing updaters:** When installing the desktop app through Scoop, disable
> **View → Check for updates at startup** and update through `scoop update perfectcup-windows`.
> Settings and logs remain preserved under `%LOCALAPPDATA%\perfectcup-windows`.

## Homebrew Cask (macOS Apple silicon)

Generate `Casks/perfectcup.rb` for `KofTwentyTwo/homebrew-tap` using [`tools/New-HomebrewCask.ps1`](../tools/New-HomebrewCask.ps1).
Installing the cask installs both `PerfectCup.app` into `/Applications` and links the bundled
full-parity `perfectcup` CLI onto `PATH`:

```sh
brew tap KofTwentyTwo/tap https://git.kof22.com/KofTwentyTwo/homebrew-tap.git
brew install --cask perfectcup
perfectcup --version
```

## Chocolatey (Windows)

`windows/build/New-DistributionManifests.ps1` also generates Chocolatey `.nuspec` and
`tools/chocolateyinstall.ps1` packages for both `perfectcup-windows` and
`perfectcup-windows-cli`, and packs `.nupkg` candidates when `choco` is installed on the
runner. All metadata is XML-escaped and every download is checksum-verified (`checksumType64 = 'sha256'`).

## Generating manifests locally

```powershell
./windows/build/New-DistributionManifests.ps1 -Version 0.5.0 -ArtifactKind Portable -ArtifactPath release/perfectcup-windows-stable-Portable.zip
./windows/build/New-DistributionManifests.ps1 -Version 0.5.0 -ArtifactKind Cli -ArtifactPath release/perfectcup-windows-cli-win-x64-0.5.0.zip
./tools/New-HomebrewCask.ps1 -Version 0.5.0 -Sha256 <dmg-sha256>
```

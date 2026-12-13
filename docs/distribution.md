# Package-manager distribution (Scoop and Chocolatey)

Signed Velopack `Setup.exe`, per-user `.msi`, portable ZIP, and single-file CLI ZIP archives
are published on Gitea Releases (`https://git.kof22.com/KofTwentyTwo/PerfectCup.Windows/releases`).
On every **stable** release (`vMAJOR.MINOR.PATCH`, no prerelease suffix),
[`.gitea/scripts/Release.ps1`](../.gitea/scripts/Release.ps1) invokes
[`build/New-DistributionManifests.ps1`](../build/New-DistributionManifests.ps1) against the
final signed release archives.

## Scoop (self-hosted Gitea bucket)

This repository is its own Scoop bucket (`bucket/perfectcup-windows.json` for the desktop app
and `bucket/perfectcup-windows-cli.json` for the standalone CLI). On every stable tag,
`Release.ps1` hashes the final signed archives, writes both manifests pointing at
`https://git.kof22.com/KofTwentyTwo/PerfectCup.Windows/releases/download/v<version>/...`
(with Gitea `checkver` and `autoupdate` keyed off `SHA256SUMS`), and opens a Gitea pull
request (`packaging/v<version>` → `main`).

Once the first stable release is published and its bucket PR is merged to `main`, install via:

```powershell
scoop bucket add perfectcup https://git.kof22.com/KofTwentyTwo/PerfectCup.Windows
scoop install perfectcup-windows       # Desktop app (adds Start Menu shortcut)
scoop install perfectcup-windows-cli   # Standalone CLI (perfectcup-windows.exe on PATH)
```

> **Avoid mixing updaters:** When installing the desktop app through Scoop, disable
> **View → Check for updates at startup** and update through `scoop update perfectcup-windows`.
> Settings and logs remain preserved under `%LOCALAPPDATA%\perfectcup-windows`.

## Chocolatey

`build/New-DistributionManifests.ps1` also generates Chocolatey `.nuspec` and
`tools/chocolateyinstall.ps1` packages for both `perfectcup-windows` and
`perfectcup-windows-cli`, and packs `.nupkg` candidates when `choco` is installed on the
runner. All metadata is XML-escaped and every download is checksum-verified (`checksumType64 = 'sha256'`).

## Generating manifests locally

To rehearse manifest generation against final signed archives without network access:

```powershell
./build/New-DistributionManifests.ps1 -Version 0.1.0 -ArtifactKind Portable -ArtifactPath release/perfectcup-windows-stable-Portable.zip
./build/New-DistributionManifests.ps1 -Version 0.1.0 -ArtifactKind Cli -ArtifactPath release/perfectcup-windows-cli-win-x64-0.1.0.zip
```

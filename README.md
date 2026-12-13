# PerfectCup for Windows

Monitor, control, and inspect your Ember Bluetooth LE coffee mug from the Windows desktop, system tray, and command line.

[![OpenSSF Scorecard](https://api.scorecard.dev/projects/github.com/KofTwentyTwo/PerfectCup.Windows/badge)](https://scorecard.dev/viewer/?uri=github.com/KofTwentyTwo/PerfectCup.Windows)
[![License: MIT](https://img.shields.io/badge/license-MIT-green)](LICENSE)
[![Platform: Windows 10/11](https://img.shields.io/badge/platform-Windows%2010%20%7C%2011-blue)](https://git.kof22.com/KofTwentyTwo/PerfectCup.Windows)
[![.NET 10](https://img.shields.io/badge/.NET-10-blueviolet)](https://dotnet.microsoft.com/)

**[Public Repository (Gitea)](https://git.kof22.com/KofTwentyTwo/PerfectCup.Windows) · [Issues, Comments & Support](https://git.kof22.com/KofTwentyTwo/PerfectCup.Windows/issues) · [Releases](https://git.kof22.com/KofTwentyTwo/PerfectCup.Windows/releases) · [Security Policy](SECURITY.md)**

| | |
| --- | --- |
| **Tier** | Product ([KofTwentyTwo standards scope](https://git.kof22.com/KofTwentyTwo/standards/src/branch/main/policies/README.md#scope)) |
| **Standards** | Conforms to [KofTwentyTwo standards](https://git.kof22.com/KofTwentyTwo/standards) with Gitea-only CI/CD ([`KofTwentyTwo/ci-workflows`](https://git.kof22.com/KofTwentyTwo/ci-workflows)); built from the KofTwentyTwo Windows AppKit template |
| **Public home & CI/CD** | [git.kof22.com/KofTwentyTwo/PerfectCup.Windows](https://git.kof22.com/KofTwentyTwo/PerfectCup.Windows) (canonical source, Gitea Actions CI/CD, signed releases, issues, comments, support, Scoop bucket; push-mirrored read-only to GitHub) |
| **Signed releases** | [Gitea Releases](https://git.kof22.com/KofTwentyTwo/PerfectCup.Windows/releases) (Authenticode-signed `Setup.exe`, per-user `.msi`, portable ZIP, single-file CLI, `SHA256SUMS`) |

---

## What PerfectCup does

PerfectCup is a native Windows desktop application (WinUI 3 + WinRT Bluetooth LE + native Win32 system tray) and single-file companion CLI built over a shared, 100%-tested UI-free core (`PerfectCup.Windows.Core`):

- **Live system tray badge & quick-control flyout:** Displays a 32×32 pixel-crisp live drink temperature badge in the Windows notification area, color-coded by state (disconnected, heating, cooling, at target, or empty). Left-click opens a compact quick-control flyout near the tray cursor (step temperature warmer/cooler, pick a preset, turn heater off, switch °F/°C, connect/disconnect, or switch mugs). Right-click opens a quick context menu; double-click opens the full debugging window.
- **Native Windows Bluetooth LE discovery & pairing:** Scans directly over Windows Runtime BLE (`Windows.Devices.Bluetooth.*`), supports extended advertisements and split `ADV_IND` / `SCAN_RSP` packets, pairs with Ember mugs in pairing mode, auto-reconnects to your last mug, and lets you switch between multiple discovered or paired mugs.
- **Calm Windows 11 Fluent Desktop App (`Home`, `Devices`, `Diagnostics`):**
  - **Home:** Consistent mug identity, live drink temperature, bounded target temperature `NumberBox` with inline steppers, mutually exclusive `°F`/`°C` toggles, temperature-labeled presets (`Latte`, `Coffee`, `Tea`), clearly separated **Heater Status** vs. **Heater Control**, separate **Battery & Endurance** card (charge %, coaster state, explicitly labeled **Battery temperature**, honest `Hardware battery health: Not reported by mug`, plus **Hybrid Observed Heating Endurance** with Guided Calibration and Passive Session tracking), separate **Liquid Level** card, and collapsible **Session History** (dual-axis accessible chart) and **Personalization** (`ColorPicker` + LED swatch + hex + mug rename) expanders.
  - **Devices:** Bluetooth LE scanning, pairing, connect/disconnect, remembered mug name preservation across generic BLE advertisements, and one-click **Connect Demo Mug** mode.
  - **Diagnostics:** Full Device State Inspector (every decoded mug property, with `DSK`/`UDSK` hidden by default and redacted as `[REDACTED]` in **Copy Debug JSON**), interactive **Raw GATT Read/Write** table, live timestamped **Protocol Events** stream, **Sync Mug Clock**, **Claim UDSK**, and **Simulate Thermal Step**.
- **Notifications, startup, & single-instance:** Native Windows toast notifications (with automatic tray notification fallback) for **Target Temperature Reached** and configurable **Low Battery** alerts (`Off`, `5%`, `10%`, `15%`, `20%`). Optional **Start with Windows** (`--minimized` straight to the system tray) and per-profile single-instance activation via the header **Menu**.
- **Offline Simulated Demo Mode:** Click **Connect Demo Mug** on **Home** or **Devices** to exercise live telemetry, controls, thermal steps, history chart, battery endurance tracking, Raw GATT read/write, and tray flyout without physical Bluetooth hardware.
- **Companion CLI (`perfectcup-windows.exe`):** Scriptable single-file executable sharing `PerfectCup.Windows.Core` for scanning, JSON telemetry snapshots, target temperature, heater off, units, LED color, rename, clock sync, and battery endurance history/calibration (`battery-history`, `battery-test`).

## Supported Ember hardware

PerfectCup recognizes Ember GATT services (`fc543622-...`, `fc543621-...`, `fc5421a1-...`), Bluetooth SIG company IDs (`0x03C1`, `0xFFFF`), and all 20 documented Ember GATT characteristics (`0x0001`–`0x0014`):

| Device family | Models recognized | Notes |
| --- | --- | --- |
| Ember Mug (1st gen) | 10 oz (`CM17`), 14 oz (`CM17P`) | Full telemetry, target temp, LED color, name |
| Ember Mug 2 | 10 oz (`CM19`/`CM21M`), 14 oz (`CM19P`/`CM21L`) | Full telemetry, target temp, LED color, name |
| Ember Mug 3 | 10 oz (`CM2510`), 14 oz (`CM2514`) | Full telemetry, target temp, LED color (hardware omits writable mug name) |
| Ember Cup | 6 oz (`CM21S`) | Full telemetry, target temp, LED color |
| Ember Travel Mug | 12 oz (`TM19`) | Full telemetry, target temp, speaker volume (`0x0009`) |
| Ember Tumbler | 16 oz (`CM21XL`) | Full telemetry, target temp, LED color |

---

## Download and install

All official releases support **Windows 10 version 1809 or later and Windows 11 (x64)** and are
self-contained (no .NET SDK or Windows App SDK runtime install required). A Bluetooth Low
Energy (BLE) adapter is required to connect to a physical Ember mug; demo mode works without
Bluetooth hardware.

### Installers and direct downloads

Published over HTTPS on [Gitea Releases](https://git.kof22.com/KofTwentyTwo/PerfectCup.Windows/releases):

| Edition | Best for | Asset |
| --- | --- | --- |
| **Stable installer (EXE)** | Everyday desktop use with automatic per-user updates (no admin rights) | `perfectcup-windows-stable-Setup.exe` |
| **Stable installer (MSI)** | Per-user Windows Installer deployments | `perfectcup-windows-stable.msi` |
| **Development preview** | Testing prerelease `vX.Y.Z-beta.N` builds side by side with stable | `perfectcup-windows-dev-Setup.exe` · `perfectcup-windows-dev.msi` |
| **Portable ZIP** | Running without installation | `perfectcup-windows-stable-Portable.zip` |
| **Standalone CLI** | Scripting and terminal control (`perfectcup-windows.exe`) | `perfectcup-windows-cli-win-x64-<version>.zip` |

Plain semantic version tags (`v1.2.3`) publish to the `stable` channel (`perfectcup-windows`);
prerelease tags (`v1.2.3-beta.1`) publish to the `dev` channel (`perfectcup-windows-dev`) with
an isolated install folder, Start Menu shortcut, and update feed so stable and dev can coexist.
Installed builds check for updates directly against Gitea Releases via **Menu → Check for updates**
(using Velopack's anonymous `GiteaSource`).

### Scoop (recommended for package-manager users)

This repository is its own Scoop bucket on `git.kof22.com`. Install either the desktop app, the CLI, or both:

```powershell
scoop bucket add perfectcup https://git.kof22.com/KofTwentyTwo/PerfectCup.Windows
scoop install perfectcup-windows       # Desktop app (adds Start Menu shortcut)
scoop install perfectcup-windows-cli   # Standalone CLI (puts perfectcup-windows.exe on PATH)
```

Update anytime with `scoop update perfectcup-windows` or `scoop update perfectcup-windows-cli`.
When managing the desktop app through Scoop, disable **Menu → Preferences → Check for updates at startup** so
Scoop remains the single updater (your settings and logs stay preserved in
`%LOCALAPPDATA%\perfectcup-windows`).

### Chocolatey

Every stable Gitea release generates verified Chocolatey `.nuspec` and install scripts (and
packs `.nupkg` candidates when `choco` is present on the runner) from the final signed ZIPs;
see [docs/distribution.md](docs/distribution.md).

---

## Verifying a release

Every release asset is Authenticode-signed (Azure Artifact Signing, SHA-256, RFC 3161
timestamp) and listed in `SHA256SUMS` published alongside the release on
[git.kof22.com/KofTwentyTwo/PerfectCup.Windows/releases](https://git.kof22.com/KofTwentyTwo/PerfectCup.Windows/releases):

```powershell
# 1. Integrity: confirm the downloaded file matches SHA256SUMS
(Get-FileHash .\perfectcup-windows-stable-Setup.exe -Algorithm SHA256).Hash

# 2. Publisher: verify the Authenticode signature, trust chain, and RFC 3161 timestamp
signtool verify /pa /all /v .\perfectcup-windows-stable-Setup.exe
Get-AuthenticodeSignature .\perfectcup-windows-stable-Setup.exe | Format-List Status, SignerCertificate, TimeStamperCertificate
```

Every owned executable and library (`PerfectCup.Windows.exe`, `PerfectCup.Windows.dll`,
`PerfectCup.Windows.Core.dll`, `KofTwentyTwo.AppKit*.dll`, `perfectcup-windows.exe`), plus
`Setup.exe`, the per-user `.msi`, and `Update.exe`, is verified with `signtool verify /pa /all /v`
before the Gitea release is published.

---

## Usage

### Pairing and connecting your Ember mug

1. Ensure your Windows PC has a Bluetooth Low Energy (BLE) adapter enabled in **Windows Settings → Bluetooth & devices**.
2. Put your Ember mug in pairing mode by holding the power button on the bottom of the mug until the LED flashes blue.
3. Open the **Devices** view (or click **Scan for Mugs** on **Home**).
4. Select your mug from the discovered list, click **Pair**, and then click **Connect**.
5. If your mug is factory-reset or unclaimed and rejects temperature writes, open **Diagnostics** and click **Claim Mug (Write UDSK)** to generate and write a random write-authorization token (never logged).

### System tray and startup options

- **Left-click tray icon:** Toggles the compact Quick Controls flyout anchored near the cursor.
- **Right-click tray icon:** Context menu (Quick Controls, Open Debug Window, Refresh Mug State, Turn Heater Off, Connect/Disconnect, Exit PerfectCup).
- **Double-click tray icon:** Restores and focuses the main window.
- **Menu → Preferences → Minimize to system tray on close:** Clicking the window close button hides PerfectCup to the system tray instead of exiting (**Menu → Exit** or tray **Exit PerfectCup** always exits cleanly).
- **Menu → Preferences → Start with Windows (minimized to tray):** Registers a per-user `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` entry launching `PerfectCup.Windows.exe --minimized`.

### Settings and custom presets

Settings and daily rolling activity logs live in `%LOCALAPPDATA%\perfectcup-windows` (override
with the `PERFECTCUP_WINDOWS_DATA_DIR` environment variable). Custom temperature presets can be
edited directly in `settings.json` (each preset clamps to Ember's safe hardware range `49.0`–`63.0` °C):

```json
{
  "Presets": [
    { "Name": "Latte", "TemperatureCelsius": 52.0 },
    { "Name": "Coffee", "TemperatureCelsius": 55.0 },
    { "Name": "Tea", "TemperatureCelsius": 60.0 }
  ]
}
```

### Command line (`perfectcup-windows.exe`)

Every mug command accepts `--simulated` to run against the built-in simulated Ember Mug 2:

```powershell
perfectcup-windows scan [--simulated]
perfectcup-windows status [--json] [--simulated]
perfectcup-windows set-temp <value> [--unit c|f] [--simulated]
perfectcup-windows heater-off [--simulated]
perfectcup-windows set-unit <c|f> [--simulated]
perfectcup-windows set-led <#RRGGBB> [--simulated]
perfectcup-windows rename <name> [--simulated]
perfectcup-windows sync-clock [--simulated]
perfectcup-windows battery-history [--json] [--simulated]
perfectcup-windows battery-test [--reset] [--simulated]
perfectcup-windows --version
perfectcup-windows --help
```

| Exit code | Meaning |
| --- | --- |
| `0` | Success |
| `1` | Operation failed (Bluetooth unavailable, no mug found, out-of-range value, or GATT error) |
| `2` | Usage error (unknown command or invalid arguments) |

### Troubleshooting Bluetooth LE

- Open **Menu → Activity log** to inspect live Bluetooth adapter status, scan lifecycle events, discovered mugs, pairing results, GATT reads/writes, and push notifications.
- If the log reports `No Bluetooth adapter was found on this PC`, verify a Bluetooth LE radio or USB BLE dongle is visible in Windows Device Manager under **Bluetooth** and turned on in **Windows Settings → Bluetooth & devices**.

---

## Building from source

Prerequisites:

- Windows 10 version 1809 or later (Bluetooth LE adapter for physical mug testing), x64 or ARM64
- [.NET 10 SDK](https://dotnet.microsoft.com/) (or newer major SDK per `global.json`)
- Optional: Visual Studio 2026 (Windows App SDK workload) or JetBrains Rider

```powershell
git clone https://git.kof22.com/KofTwentyTwo/PerfectCup.Windows.git
cd PerfectCup.Windows

# Restore locked dependencies and build with warnings as errors
dotnet restore PerfectCup.Windows.slnx -p:Platform=x64 --locked-mode
dotnet build PerfectCup.Windows.slnx -p:Platform=x64 -warnaserror

# Unit tests and 100% line coverage gate (Core + CLI)
dotnet test tests/PerfectCup.Windows.Core.Tests --no-build --settings coverage.runsettings --collect:"XPlat Code Coverage" --results-directory TestResults
dotnet test tests/PerfectCup.Windows.Cli.Tests --no-build --settings coverage.runsettings --collect:"XPlat Code Coverage" --results-directory TestResults
./build/Assert-Coverage.ps1 -ResultsDirectory TestResults -Packages PerfectCup.Windows.Core,perfectcup-windows

# BLE parser fuzz suite (3,000 deterministic inputs; K22-TEST-25)
dotnet test tests/PerfectCup.Windows.Core.Tests --no-build --filter Category=Fuzz

# End-to-end FlaUI desktop UI tests (requires an interactive desktop)
dotnet test tests/PerfectCup.Windows.UiTests --no-build

# Code style & analyzer format gate (build the WinUI project directly for x64 first)
dotnet build src/PerfectCup.Windows/PerfectCup.Windows.csproj -p:Platform=x64 -warnaserror --no-restore
$env:Platform = 'x64'
dotnet format PerfectCup.Windows.slnx --verify-no-changes --severity warn --no-restore
Remove-Item Env:Platform
```

### Project layout

| Project | Purpose | Coverage gate |
| --- | --- | --- |
| `src/PerfectCup.Windows` | WinUI 3 shell, WinRT BLE transport, native Win32 tray icon & flyout, Gitea Velopack updater, chart, toast notifier | UI + manual hardware tests |
| `src/PerfectCup.Windows.Core` | UI-free Ember GATT codec, mug state machine, alerts, tray formatter, simulated transport | **100% line coverage** |
| `src/PerfectCup.Windows.Cli` | Single-file command-line head (`perfectcup-windows.exe`) over `PerfectCup.Windows.Core` | **100% line coverage** |
| `tests/PerfectCup.Windows.Core.Tests` | Unit, integration, and BLE parser fuzz tests (`Category=Fuzz`) | — |
| `tests/PerfectCup.Windows.Cli.Tests` | In-process CLI command & error-path tests | — |
| `tests/PerfectCup.Windows.UiTests` | FlaUI/UIA3 end-to-end tests launching the real built `.exe` | — |

Package versions are centralized in `Directory.Packages.props` and locked in each project's
`packages.lock.json`. All CI/CD runs exclusively on Gitea (`.gitea/workflows/build.yaml` and
`.gitea/workflows/release.yaml`); release signing and distribution runbooks live in
[docs/RELEASING.md](docs/RELEASING.md), [docs/release-signing.md](docs/release-signing.md),
and [docs/distribution.md](docs/distribution.md).

---

## Support, comments, and issues

Use our public Gitea repository for all questions, comments, bug reports, and feature requests:

- **Project home & comments:** [git.kof22.com/KofTwentyTwo/PerfectCup.Windows](https://git.kof22.com/KofTwentyTwo/PerfectCup.Windows)
- **Bug reports, feature requests, and support:** [git.kof22.com/KofTwentyTwo/PerfectCup.Windows/issues](https://git.kof22.com/KofTwentyTwo/PerfectCup.Windows/issues)

When filing a bug report, please include your PerfectCup version (**Menu → About PerfectCup**), your
Windows version, your Ember mug model, and relevant lines from **Menu → Activity log** or
**Diagnostics → Copy Debug JSON** (which automatically redacts `DSK` and `UDSK`).

Only the latest minor release receives fixes; see [SECURITY.md](SECURITY.md#supported-versions)
for the full support lifecycle policy.

## Security

**Do not open a public issue for a security vulnerability.** Report security issues privately
following [SECURITY.md](SECURITY.md). Architecture and attack-surface documentation live in
[docs/security/threat-model.md](docs/security/threat-model.md),
[docs/security/fuzzing.md](docs/security/fuzzing.md), and
[docs/security/best-practices.md](docs/security/best-practices.md).

## Contributing

Contributions are welcome. See [CONTRIBUTING.md](CONTRIBUTING.md) for prerequisites, branch
naming, signed Conventional Commits (`git commit -S -s`), Gitea CI gates, and coding
standards.

## Credits and license

- Licensed under the [MIT License](LICENSE). Copyright (c) 2026 James Maes.
- Built with [KofTwentyTwo.AppKit](https://git.kof22.com/KofTwentyTwo/AppKit),
  [CommunityToolkit.Mvvm](https://github.com/CommunityToolkit/dotnet),
  [Velopack](https://github.com/velopack/velopack),
  [Windows App SDK](https://github.com/microsoft/WindowsAppSDK), and `.NET 10`.
- Ember BLE GATT protocol documentation informed by the open-source Ember community
  ([orlopau/ember-mug](https://github.com/orlopau/ember-mug),
  [sopelj/python-ember-mug](https://github.com/sopelj/python-ember-mug)) and KofTwentyTwo's
  macOS companion [PerfectCup](https://git.kof22.com/KofTwentyTwo/PerfectCup).

# PerfectCup

Monitor, control, and inspect your Ember Bluetooth LE smart mug across **Windows**, **macOS**, and **iPhone & iPad**.

Pair your mug once, leave PerfectCup running in the Windows system tray or macOS menu bar, or check in from your iPhone or iPad. Every platform runs locally over Bluetooth Low Energy with no cloud account, and includes a built-in **Demo Mug** to explore the app without hardware.

**[Latest releases](https://git.kof22.com/KofTwentyTwo/PerfectCup/releases)** · **[Report a problem](https://git.kof22.com/KofTwentyTwo/PerfectCup/issues)** · **[Screenshots](docs/screenshots/README.md)** · **[Apple guide](docs/apple-platforms.md)**

![PerfectCup Home with the demo mug heating to 135.5 °F, drink presets and battery charge](docs/screenshots/home.png)

## Platforms & Sub-Projects

| Directory | Platform / Role | Tech Stack | Distribution |
| --- | --- | --- | --- |
| [`windows/`](windows/) | Windows 10/11 desktop, tray & CLI | C# / .NET 10, WinUI 3, AppKit, Velopack | Signed `Setup.exe`, per-user `.msi`, Portable ZIP, CLI ZIP, Gitea self-update, Scoop (`bucket/`), Chocolatey |
| [`apple/`](apple/) | Shared Apple Core & SwiftUI components | Swift 6 (`@Observable`), CoreBluetooth, Swift Charts | Local SwiftPM library consumed by `macos/` and `ios/` |
| [`macos/`](macos/) | Native macOS menu bar, desktop app & CLI | Swift 6, SwiftUI (`macOS 14+`, Apple silicon) | Signed `.app` / `.dmg` (with bundled `perfectcup` CLI) + standalone CLI `.tar.gz` on Gitea Releases, Homebrew Cask (`KofTwentyTwo/homebrew-tap`) |
| [`ios/`](ios/) | Universal iPhone & iPad app | Swift 6, SwiftUI (`iOS / iPadOS 17+`), CoreBluetooth | Apple TestFlight & App Store Connect (`com.kof22.perfectcup.mobile`) |
| [`shared/`](shared/) | Shared protocol vectors & brand assets | Canonical JSON BLE test vectors & SVGs | Verified by both C# (xUnit) and Swift (Swift Testing) |

## Download & Install

### Windows 10 / 11 (x64)

- **[Windows Setup (EXE)](https://git.kof22.com/KofTwentyTwo/PerfectCup/releases/download/latest/perfectcup-windows-stable-Setup.exe)** — signed per-user installer with automatic Gitea updates.
- **[Windows Installer (MSI)](https://git.kof22.com/KofTwentyTwo/PerfectCup/releases/download/latest/perfectcup-windows-stable.msi)** — signed per-user MSI.
- **[Portable ZIP](https://git.kof22.com/KofTwentyTwo/PerfectCup/releases/download/latest/perfectcup-windows-stable-Portable.zip)** & **Standalone CLI ZIP** — available on [Gitea Releases](https://git.kof22.com/KofTwentyTwo/PerfectCup/releases/latest).
- **Scoop:**
  ```powershell
  scoop bucket add perfectcup https://git.kof22.com/KofTwentyTwo/PerfectCup
  scoop install perfectcup-windows
  scoop install perfectcup-windows-cli
  ```

### macOS (Apple silicon, macOS 14+)

- Download `PerfectCup-<version>-macos-arm64.dmg` (includes the bundled `perfectcup` CLI) or `PerfectCup-<version>-cli-macos-arm64.tar.gz` from [Gitea Releases](https://git.kof22.com/KofTwentyTwo/PerfectCup/releases), or install via Homebrew (links `perfectcup` on `PATH`):
  ```sh
  brew tap KofTwentyTwo/tap https://git.kof22.com/KofTwentyTwo/homebrew-tap.git
  brew install --cask perfectcup
  ```

### Full-Parity CLI (Windows & macOS)

Both `perfectcup-windows` (Windows) and `perfectcup` (macOS) expose the full shared Core control surface without launching the GUI:

```sh
perfectcup scan --simulated
perfectcup status --simulated --json
perfectcup set-temp 58 C --simulated
perfectcup step-temp +1 --simulated
perfectcup apply-preset Tea --simulated
perfectcup heater-off --simulated
perfectcup heater-on --simulated
perfectcup settings --auto-reconnect true --low-battery 15
```

### iPhone & iPad (iOS / iPadOS 17+)

- Universal iPhone & iPad build (`com.kof22.perfectcup.mobile`) distributed via Apple TestFlight / App Store Connect. See [docs/apple-platforms.md](docs/apple-platforms.md) for local Xcode builds and physical-device checks.

## Supported Ember Hardware

| Device family | Models | Capabilities |
| --- | --- | --- |
| Ember Mug (1st gen) | 10 oz (`CM17`), 14 oz (`CM17P`) | Full telemetry, target temp, LED color, name |
| Ember Mug 2 | 10 oz (`CM19`/`CM21M`), 14 oz (`CM19P`/`CM21L`) | Full telemetry, target temp, LED color, name |
| Ember Mug 3 | 10 oz (`CM2510`), 14 oz (`CM2514`) | Full telemetry, target temp, LED color |
| Ember Cup | 6 oz (`CM21S`) | Full telemetry, target temp, LED color |
| Ember Travel Mug | 12 oz (`TM19`) | Full telemetry, target temp, speaker volume |
| Ember Tumbler | 16 oz (`CM21XL`) | Full telemetry, target temp, LED color |

## Build from Source

### Windows
```powershell
Push-Location windows
dotnet restore PerfectCup.Windows.slnx -p:Platform=x64 --locked-mode
dotnet build PerfectCup.Windows.slnx -p:Platform=x64 -warnaserror --no-restore
dotnet test tests/PerfectCup.Windows.Core.Tests --no-build
dotnet test tests/PerfectCup.Windows.Cli.Tests --no-build
Pop-Location
```

### macOS & Shared Apple Core
```sh
(cd apple && swift test)
(cd macos && swift test)
bash macos/scripts/mac-package.sh build
```

### iOS & iPadOS
```sh
xcodebuild -project ios/PerfectCup.xcodeproj -scheme PerfectCup \
  -configuration Debug -destination 'generic/platform=iOS Simulator' \
  CODE_SIGNING_ALLOWED=NO build
```

## Security, Standards & License

- **Security:** Report security concerns privately following [SECURITY.md](SECURITY.md). Raw DSK/UDSK keys are never logged or exported unredacted.
- **Standards:** Follows the Product tier of [KofTwentyTwo standards](https://git.kof22.com/KofTwentyTwo/standards). All CI/CD runs exclusively on `git.kof22.com`, push-mirrored read-only to GitHub.
- **License:** [MIT License](LICENSE). Copyright (c) 2026 James Maes.
- **Credits:** Built with [KofTwentyTwo.AppKit](https://git.kof22.com/KofTwentyTwo/AppKit), Velopack, WinUI 3, SwiftUI, and Ember BLE protocol community documentation (`orlopau/ember-mug`, `sopelj/python-ember-mug`, and Matthew Nitschke's MIT-licensed `EmberMate`).

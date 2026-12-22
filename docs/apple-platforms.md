# PerfectCup on macOS, iPhone, and iPad

PerfectCup's Apple editions share one pure-Swift 6 package ([`apple/`](../apple/)) containing the Ember BLE protocol codec, CoreBluetooth transport, deterministic Demo Mug simulator, battery endurance tracker, alert evaluator, and shared SwiftUI dashboard components.

## Architecture

- **`apple/` (`PerfectCupCore` + `PerfectCupUI`)**: macOS 14+ and iOS/iPadOS 17+, zero external dependencies, strict Swift 6 concurrency (`@MainActor @Observable`, `Sendable` value types), and a 3,000-case deterministic BLE parser fuzz suite.
- **`macos/` (`PerfectCupMac`)**: Native Apple silicon menu bar (`MenuBarExtra` with live temperature/charging badge and instant popover controls) plus full resizable Dashboard window (`Home`, `Devices`, `Settings`, `Diagnostics`, `About`) and `Settings` scene. Bundle ID: `com.kof22.PerfectCup` (local previews use `com.kof22.PerfectCup.preview`).
- **`ios/` (`PerfectCup.xcodeproj`)**: Universal iPhone & iPad app (`TARGETED_DEVICE_FAMILY = "1,2"`, `IPHONEOS_DEPLOYMENT_TARGET = 17.0`) using an adaptive `TabView` on compact widths (iPhone) and `NavigationSplitView` on regular widths (iPad). Bundle ID: `com.kof22.perfectcup.mobile`. Includes `PrivacyInfo.xcprivacy` (no tracking, no data collection).

## Local Build & Verification (Apple silicon)

```sh
# 1. Shared Apple Core unit tests + 3,000-case BLE fuzz suite
(cd apple && swift test)

# 2. macOS app tests & local preview bundle
(cd macos && swift test)
bash macos/scripts/mac-package.sh build 0.4.0

# 3. Universal iPhone & iPad simulator build (warnings as errors)
xcodebuild -project ios/PerfectCup.xcodeproj -scheme PerfectCup \
  -configuration Debug -destination 'generic/platform=iOS Simulator' \
  CODE_SIGNING_ALLOWED=NO build
```

## Packaging, Notarization & TestFlight

### macOS Release Bundle & Homebrew Cask

1. Build and sign with Developer ID Application + hardened runtime (`com.kof22.PerfectCup`), notarize via `xcrun notarytool submit --wait`, and staple with `xcrun stapler staple`.
2. Verify the signed bundle:
   ```sh
   bash macos/scripts/mac-package.sh verify /absolute/path/PerfectCup.app TEAM_ID
   ```
3. Build the release DMG:
   ```sh
   bash macos/scripts/mac-package.sh dmg /absolute/path/PerfectCup.app /absolute/path/PerfectCup-0.4.0-macos-arm64.dmg
   ```
4. Generate the Homebrew Cask formula for `KofTwentyTwo/homebrew-tap`:
   ```powershell
   pwsh -NoProfile -File ./tools/New-HomebrewCask.ps1 -Version 0.4.0 -Sha256 <sha256>
   ```

### iPhone & iPad TestFlight / App Store Connect

1. Confirm `com.kof22.perfectcup.mobile` exists in App Store Connect under the James Maes team with Bluetooth usage description (`NSBluetoothAlwaysUsageDescription`) and `bluetooth-central` background mode.
2. Archive and export with automatic App Store Connect signing:
   ```sh
   APPLE_TEAM_ID=<TEAM_ID> bash ios/scripts/ios-archive.sh 0.4.0 1
   ```
3. Upload the signed IPA via Xcode Organizer or `xcrun altool` / App Store Connect API, verify processing in TestFlight (`James Only` internal group first, then `Private Preview`), and complete the physical-device acceptance matrix below before public App Store submission.

## Physical Acceptance Matrix

| Check | macOS | iPhone | iPad |
| --- | --- | --- | --- |
| Clean signed launch + Demo Mug toggle, presets, heater on/off | Pending | Pending | Pending |
| CoreBluetooth permission prompt, scan, pair & connect to real Ember mug | Pending | Pending | Pending |
| Live temperature push events, target write, LED colour confirmation | Pending | Pending | Pending |
| Background / sleep / wake reconnect & target-reached / low-battery notifications | Pending | Pending | Pending |
| Redacted diagnostics JSON export (DSK/UDSK omitted) | Pending | Pending | Pending |
| VoiceOver labels, Dynamic Type, compact/regular split-view rotation | Pending | Pending | Pending |

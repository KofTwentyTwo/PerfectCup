# Threat model: PerfectCup

<!-- K22-SDLC-03. Update in any pull request that changes the attack surface, and review
     in every MINOR/MAJOR release checklist (K22-SEC-30). Method: data flow + STRIDE. -->

- **Version reviewed:** 0.5.0 · **Last reviewed:** 2026-12-23

## 1. What the product is and does

PerfectCup is a cross-platform Ember Bluetooth Low Energy (BLE) smart mug companion covering:

- **Windows 10/11 (x64):** WinUI 3 desktop + system tray app (`PerfectCup.Windows.exe`) and full-parity CLI (`perfectcup-windows.exe`) over `PerfectCup.Windows.Core`, distributed as Authenticode-signed Velopack `Setup.exe`, per-user `.msi`, Portable ZIP, CLI ZIP, and Scoop bucket from `https://git.kof22.com/KofTwentyTwo/PerfectCup`.
- **macOS (Apple silicon, macOS 14+):** Native SwiftUI menu bar + desktop app (`PerfectCup.app`) and full-parity CLI (`perfectcup`) over `PerfectCupCore`, distributed as signed `.dmg` and standalone CLI tarball on Gitea Releases and via `KofTwentyTwo/homebrew-tap`.
- **iPhone & iPad (iOS / iPadOS 17+):** Universal SwiftUI app (`com.kof22.perfectcup.mobile`) over `PerfectCupCore` distributed via Apple TestFlight / App Store Connect.

Every platform runs 100% locally over OS BLE APIs (WinRT Bluetooth LE / Apple CoreBluetooth) with no cloud backend or telemetry collection.

## 2. Actors and components

| Actor or component | Description | Trust level |
| --- | --- | --- |
| User | The person running PerfectCup | Trusted for their own data and paired mug |
| Windows shell & CLI (`PerfectCup.Windows.exe`, `perfectcup-windows.exe`) | WinUI 3 app, Win32 tray icon/flyout, WinRT BLE transport, Velopack Gitea updater, CLI | Runs as the user |
| Apple shells & CLI (`PerfectCup.app`, `perfectcup`, iOS app) | SwiftUI apps, macOS menu bar & CLI, CoreBluetooth transport, `UserNotifications` | Runs as the user (sandboxed on iOS) |
| Shared Cores (`PerfectCup.Windows.Core`, `PerfectCupCore`) | Ember BLE protocol codecs verified against `shared/protocol/ember-vectors.json`, target coordinators, alert evaluators, battery endurance trackers | Runs as the user |
| Nearby BLE devices | Ember mugs and arbitrary unauthenticated BLE advertisers in radio range | Untrusted binary input |
| Gitea Releases (`git.kof22.com`) | Atomic cross-platform signed releases, update feed, Scoop manifests, SBOMs, `SHA256SUMS` / `SHA256SUMS-macos` | Self-hosted HTTPS server |

## 3. Data flow and trust boundaries

```mermaid
flowchart LR
    ble(["Nearby BLE Devices<br/>(Advertisements &amp; GATT)"]) -- BLE Radio --> transport[Platform BLE Transport<br/>WinRT BLE / CoreBluetooth]
    user([User]) --> ui[Desktop / Mobile UI &amp; CLI]
    transport --> core[Shared Core<br/>Protocol Codec &amp; Controller]
    ui --> core
    core --> data[("User-Local App Data<br/>settings.json · battery-endurance.json · logs")]
    ui -- HTTPS --> gitea[(Gitea Releases<br/>git.kof22.com)]
    subgraph machine [Trust boundary: the user's device and account]
        transport
        ui
        core
        data
    end
```

## 4. External interfaces

| Interface | Direction | Data | Authenticated? | Validated where? |
| --- | --- | --- | --- | --- |
| BLE advertisements (manufacturer data, local name, service UUIDs) | In | Binary frames from any nearby BLE device | Unauthenticated | `EmberProtocolCodec.DecodeModelInfo` / `decodeModelInfo` (length/bounds checks, non-throwing, fuzzed) |
| BLE GATT characteristics & push notifications | In/out | Binary telemetry, temperatures, LED RGBA, mug name, clock, DSK/UDSK | OS BLE link / pairing | C# & Swift `EmberProtocolCodec` validated against `shared/protocol/ember-vectors.json` + 3,000-case fuzz suites |
| UI, tray/menu bar, and CLI controls | In | Target temperature, unit, presets, hex LED color, mug name, raw GATT | Signed-in user | Both cores enforce `0` (off) or `49.0–63.0 °C` (including raw writes), `1–16` ASCII allowlist for mug names, strict hex parsing |
| Local `settings.json` & `battery-endurance.json` | In/out | Preferences, last mug ID/address, presets, endurance trials | OS user profile / sandbox ACLs | Sanitized on load & save; CLI runs with `persistAlertState: false` so alert state is not mutated unexpectedly |
| Activity logs, GATT UI & JSON diagnostics export | Out | Operational messages & redacted snapshots | User-initiated | DSK/UDSK are ALWAYS redacted (`[REDACTED]`) in logs, GATT UI (`displayHex`), CLI `read-raw`/`write-raw`, and JSON exports; personal/device identifiers (mug name, MAC/UUID, serial, mug ID, last location) are redacted by default unless `--include-identifiers` / `includeIdentifiers: true` is explicitly passed |
| Update & distribution feeds (`git.kof22.com`, Homebrew, Scoop, TestFlight) | In | Release artifacts, SBOMs, checksums | TLS + platform code signing | Authenticode (`signtool verify /pa /all /v`), Apple codesign/notarization, `SHA256SUMS` / `SHA256SUMS-macos` |

## 5. Assets

- Integrity of installed Windows, macOS, and iOS binaries, CLIs, and update channels.
- Safe physical operation of the user's Ember mug (preventing out-of-range temperature writes via UI, CLI, or raw GATT).
- Confidentiality of mug DSK/UDSK authentication keys and user-identifying device metadata in logs, diagnostics UI, and exported JSON.
- Availability and stability of UI/CLI/BLE sessions in the presence of malformed nearby BLE traffic, slow GATT writes, or unexpected disconnects.

## 6. Threats (STRIDE)

| # | Boundary / component | Category | Threat | Likelihood | Impact | Mitigation | Status |
| --- | --- | --- | --- | --- | --- | --- | --- |
| T1 | Release & update pipeline | Tampering | Partial or unsigned release exposed to users | Low | Critical | Atomic draft-then-publish workflow verifies complete Windows + Apple asset sets before flipping `draft = false`; Windows owned binaries/installers verified with `signtool verify /pa /all /v`; macOS bundles sealed and checked with `codesign --verify --deep --strict`; `SHA256SUMS` + `SHA256SUMS-macos` + CycloneDX 1.6 SBOMs published | Mitigated |
| T2 | BLE advertisements & GATT reads | Denial of service / Tampering | Malformed nearby BLE frames crash decoders or corrupt live state | Medium | Medium | Non-throwing bounds-checked C# and Swift decoders verified against canonical `shared/protocol/ember-vectors.json` and 3,000-case deterministic fuzz suites on both platforms | Mitigated |
| T3 | GATT write path (UI, CLI, raw) | Tampering / Safety | Out-of-range temperature or invalid mug name written to hardware | Low | Medium | Both C# and Swift cores reject non-zero targets outside `49.0–63.0 °C` and non-allowlisted mug names on both typed and raw GATT writes; multi-mug CLI mutations fail closed without `--device` | Mitigated |
| T4 | Diagnostics UI, logs & JSON exports | Information disclosure | DSK/UDSK keys or personal device identifiers leak in screenshots or bug reports | Medium | Low | DSK/UDSK masked as `[REDACTED]` in GATT UI (`displayHex`), protocol traces, CLI output, and JSON exports; personal identifiers redacted by default in `BuildDebugJson()` / `exportRedactedDiagnosticsJSON()` | Mitigated |
| T5 | CoreBluetooth / WinRT async lifecycle | Denial of service | Hung continuations, stale callbacks across disconnects, or poll/write races | Medium | Medium | Session-scoped generation guards, explicit connect/discovery/GATT timeouts, serialized GATT queues, and stale-poll rejection in both Windows and Apple cores | Mitigated |
| T6 | Local settings & install folder | Tampering / EoP | Malformed `settings.json` or DLL planting | Low | High | Per-user install under `%LOCALAPPDATA%` / `/Applications`; strict settings sanitization on load/save; persistence errors surfaced instead of silently dropped | Mitigated |

## 7. Accepted risks

- In-app Velopack updates trust HTTPS transport and `git.kof22.com` (Authenticode signatures protect user-run installers, portable archives, and Scoop installs; Velopack verifies SHA hashes during in-app apply).
- Ember mugs use unauthenticated BLE advertisements for discovery; pairing is user-initiated and automatic reconnection only targets previously paired/connected mugs.

## 8. Review log

| Date | Version | Reviewer | Changes |
| --- | --- | --- | --- |
| 2026-12-23 | 0.5.0 | Full monorepo audit & hardening | Expanded threat model to cover unified Windows + macOS + iOS monorepo, full-parity Windows & macOS CLIs, Apple CoreBluetooth session/timeout hardening, DSK/UDSK hex redaction in Apple Diagnostics UI, default identifier redaction in JSON exports, and atomic draft-then-publish cross-platform releases. |
| 2026-12-17 | 0.3.0 | Codex release review | Reviewed temperature steps, preset writes and active mug selection. |
| 2026-12-12 | 0.1.0-dev | maintainer | Initial PerfectCup Windows threat model. |

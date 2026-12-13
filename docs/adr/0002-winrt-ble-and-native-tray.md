# ADR-0002: Native WinRT Bluetooth LE and Win32 system tray without third-party wrappers

- **Date:** 2026-12-12
- **Status:** Accepted

## Context

PerfectCup needs two Windows platform capabilities beyond the AppKit template baseline:

1. Communicating with Ember mugs over Bluetooth Low Energy (advertisements, pairing, GATT read/write, and push-event notifications).
2. Showing live connection status and drink temperature in the Windows system tray with a quick-control flyout and context menu.

KofTwentyTwo's dependency standard (`K22-DEP-01`) requires preferring native platform APIs over third-party runtime packages whenever the platform can reasonably do the job.

## Decision

1. **Bluetooth LE:** Implement `IEmberBluetoothTransport` in `PerfectCup.Windows` directly over the Windows SDK's `Windows.Devices.Bluetooth.*` WinRT APIs (already provided by `net10.0-windows10.0.19041.0`). Keep all binary protocol encoding/decoding, state management, and the simulated mug transport in UI-free `PerfectCup.Windows.Core` at 100% line coverage.
2. **System tray icon & flyout:** Implement `TrayIconManager` directly over Win32 `Shell_NotifyIconW`, `CreateDIBSection`, `CreateIconIndirect`, and `TrackPopupMenuEx`, rendering a crisp 32x32 pixel-font temperature badge without `System.Drawing` or a third-party tray package. Implement `TrayFlyoutWindow` as a borderless WinUI 3 popover window anchored near the tray cursor.

## Consequences

- Zero additional third-party runtime NuGet dependencies beyond the AppKit template baseline.
- `PerfectCup.Windows.Core` remains 100% platform-independent, unit-testable, and fuzzable without Bluetooth hardware.
- `TrayIconManager` and `WinRtEmberBluetoothTransport` are thin Windows-only adapters in `src/PerfectCup.Windows` covered by manual hardware verification and FlaUI end-to-end tests.

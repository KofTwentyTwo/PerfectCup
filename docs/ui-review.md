# PerfectCup desktop usability review

An independent reviewer looked only at the supplied Home screenshot. The review started with the tasks of checking a drink, changing the target, choosing a mug and controlling alerts. It could identify visible inconsistencies, but could not establish how the closed menus, Bluetooth hardware or keyboard navigation behaved.

## Findings and changes

| Priority | Finding | Design decision |
| --- | --- | --- |
| High | A measured 145.0°F and a confirmed 144.5°F are plausible together. An editor showing 144 leaves the user guessing what Apply will send. | Match the editor to the reported precision, label the unit, and enable Apply target for a change. Preserve the draft during polling. Convert it on unit changes and clear it when switching mugs. Keep the heater command separate. |
| High | The generic Menu button hides preferences. The device name and Devices command appear twice, and an unknown model reads like a fault. | Use a native File, Mug, View and Help menu bar. Show the active mug once and keep connection state legible without color. Keep detailed model information in Diagnostics. |
| High | Frequently used preferences need a predictable location. | Make Settings a navigation destination and a File command. Lead with automatic connections and notifications. Keep both the alert threshold and drink-ready preference when muted. |
| Medium | Endurance instructions and calibration commands compete with the current drink. The liquid level repeats the drink state. | Keep battery, coaster and fill level visible. Put advanced battery details behind Health and endurance. Stack the cards on narrow windows. |
| Medium | People reporting a problem need an easy way to identify their installed build. | Put About PerfectCup and update checks under Help and in Settings. Copy version includes the app name and build only. |

Settings opens in the main window so it shares navigation and never covers the dashboard in a separate floating window. Temperature units, name and LED remain on Home because they change the active device. Presets keep their existing one-click behavior. The reviewer suggested staging presets for confirmation, which would change how existing users apply one.

## Tray quick controls

The previous panel gave Debug, Demo Mug and Exit the same visual weight as adjusting a drink. The battery label abbreviated charging even though the mug reports coaster contact. A fixed height could also leave the status message partially hidden.

Quick controls now show the mug name, connection, charge and coaster status together. The drink temperature and heater switch share the first row, with the target between the step buttons below. Each preset displays its actual target. Turning heat off keeps the last active target available for resume. Open PerfectCup and Settings lead directly to the corresponding pages. Disconnect and Exit remain available by right-clicking the tray icon. The Devices page handles demo mode and pairing.

The window measures the controls at the monitor scale, wraps additional presets into rows and scrolls when vertical space runs out. When disconnected it shows a single route to Devices.

## Verification

Use [the isolated desktop runner](../build/Invoke-IsolatedUiTests.ps1) after building. It creates a separate Win32 desktop, launches the test process there and leaves the interactive desktop active. Both the test session and app check the desktop name before starting. An ordinary test invocation skips these UI cases. Each test gets temporary app data, simulated Bluetooth, and no tray icon or Windows toast registration.

The automated checks cover menu commands, version display, theme persistence, connection preferences, muted alerts, target precision across unit changes and refresh, LED readback and the narrow layout. The private desktop shares the Windows account. During automation, focus changes can arrive before a control receives its invocation. The isolated test mode disables automatic dismissal on focus loss. Check outside-click dismissal, Escape and multi-monitor placement separately on an interactive test system.

Before promoting this design, check keyboard-only use, Narrator announcements, Windows contrast themes, 200% text scaling and physical switching between two mugs on a dedicated test system.

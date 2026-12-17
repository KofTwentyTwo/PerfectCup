# PerfectCup for Windows in pictures

[Download the latest Windows installer](https://git.kof22.com/KofTwentyTwo/PerfectCup.Windows/releases/download/latest/perfectcup-windows-stable-Setup.exe) · [Setup and troubleshooting](../../README.md)

These screenshots use the built-in demo mug. Choose **Connect Demo Mug** on Home to follow along without Bluetooth hardware.

[Pairing](#pairing) · [Home](#home) · [Quick controls](#quick-controls) · [Settings](#settings) · [Personalization](#personalization) · [Battery and history](#battery-and-history) · [Diagnostics](#diagnostics) · [About](#about)

## Pairing

On your first visit, choose **Scan for Mugs** to look for your mug or **Connect Demo Mug** to explore.

![The first Home screen offers a Bluetooth scan or a demo mug](welcome.png)

On **Devices**, select the mug you recognize. Choose **Pair** for a new mug or **Connect** for one Windows already knows.

![Bluetooth discovery with a simulated Ember Mug 2 and the Pair and Connect buttons](devices.png)

## Home

Read the current temperature on the left and the target beside it. Battery charge, coaster status and liquid level appear on the right.

![Desk Mug heating from 133.7 °F toward 135.5 °F with 86% charge and 80% liquid remaining](home.png)

### Changing the target

The number in **Set target** is your edit. The **Target** above it stays at the mug’s current setting until you select **Apply target**. Choose a preset to send that temperature immediately.

![Dark theme with 144.5 °F entered and the previous target of 135.5 °F still active](target-edit.png)

### Compact layout

In a narrow window, battery and liquid readings move below the temperature controls. Use **°C** or **°F** to change units.

![Narrow Home window in Celsius with the battery card below the temperature controls](compact.png)

## Quick controls

Click the tray icon or choose **View → Quick controls**. Use **−** and **+** to adjust the target, or choose a drink preset. The gear opens Settings.

| Tea selected | Heater off |
| --- | --- |
| ![Tea is selected at 140 °F and the heater is on](quick-controls.png) | ![With the heater off, choose a preset or switch the heater back on](heater-off.png) |

When the mug is disconnected, **Manage devices** takes you to the pairing screen.

![Disconnected tray panel with Manage devices and Open PerfectCup](disconnected.png)

## Settings

Open **File → Settings** or press **Ctrl+,**. In this example, PerfectCup looks for paired mugs, keeps multiple connections open and warns once when a mug is off its coaster and drops to 5%. [See the notification controls up close](notifications.png).

Under **Appearance and startup**, pick a theme, choose whether PerfectCup starts at sign-in and decide what closing the window does. If you keep it running in the tray, use **File → Exit** to quit.

![Settings with automatic connections, a 5% battery warning, startup options, updates and support](settings.png)

## Personalization

Expand **Personalization** on Home to change the LED color or rename a supported mug. The message below the colors confirms the value the mug reported back.

![The demo mug confirms blue, hex value #2563EB, beside the mug name field](personalization.png)

## Battery and history

Open **Health and endurance** to see how many off-coaster heating runs count toward your baseline. The battery percentage tells you the current charge. Endurance compares how long the mug heats between charges.

![Battery temperature and a baseline waiting for three qualifying heating runs](battery.png)

Choose **Start Guided Test** to see the next step. Here the mug is still on its coaster.

![Guided test waiting for the mug to be lifted from the coaster, with Cancel Test available](guided-test.png)

Expand **Session History** to compare drink temperature with the target over time.

![Session History chart for a simulated heating session](history.png)

## Diagnostics

Use **Diagnostics** to check the connection, mug model, firmware and live sensor readings. The example uses simulated identifiers. Leave **Reveal DSK / UDSK** unchecked and remove personal identifiers before sharing a screenshot.

![Device state inspector for the simulated Ember Mug 2 with device keys hidden](diagnostics.png)

The **Raw GATT Characteristics** list and **Live Push Events & Protocol Trace** show the Bluetooth readings behind the dashboard.

![Bluetooth characteristic values and events from the demo mug](trace.png)

Open **View → Activity log** to check recent connections and refreshes. **Errors only** filters the log when troubleshooting.

![Activity log with connection and refresh entries for the simulated mug](activity-log.png)

## About

Choose **Help → About PerfectCup**. Use **Copy version** to include your build number in a [support request](https://git.kof22.com/KofTwentyTwo/PerfectCup.Windows/issues).

![About PerfectCup with version, license, open source components and Copy version](about.png)

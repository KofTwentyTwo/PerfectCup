# Advanced PerfectCup controls

[Back to setup and troubleshooting](../README.md)

## Custom temperature presets

Exit PerfectCup before editing your presets. Your settings, presets, battery endurance history, and daily logs are stored locally in `%LOCALAPPDATA%\perfectcup-windows` (no cloud account or telemetry). Edit `Presets` in `settings.json` to customize your quick buttons (temperatures automatically stay within Ember's safe `49.0`–`63.0` °C / `120`–`145` °F range):

```json
{
  "Presets": [
    { "Name": "Latte", "TemperatureCelsius": 52.0 },
    { "Name": "Coffee", "TemperatureCelsius": 55.0 },
    { "Name": "Tea", "TemperatureCelsius": 60.0 }
  ]
}
```

## Command line (`perfectcup-windows.exe`)

The CLI targets one mug per command. Use `--simulated` to test without physical hardware:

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

For a guided battery test, charge the mug to at least 90%, fill it and run `perfectcup-windows battery-test`. The command sets the target to 57.2 °C (135 °F). Lift the mug off the coaster and leave the terminal open. The command polls every 15 seconds until the test finishes or is interrupted. The simulated command previews the instructions and exits. `battery-test --reset` removes stored trials for the connected mug.

| Exit code | Meaning |
| --- | --- |
| `0` | Success |
| `1` | Operation failed (Bluetooth unavailable, no mug found, out-of-range value, or GATT error) |
| `2` | Usage error (unknown command or invalid arguments) |

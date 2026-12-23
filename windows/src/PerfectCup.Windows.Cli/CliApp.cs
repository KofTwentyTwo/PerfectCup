/*
 * Copyright (c) 2026 James Maes
 * SPDX-License-Identifier: MIT
 */

using System.Globalization;
using System.Reflection;
using KofTwentyTwo.AppKit;
using KofTwentyTwo.AppKit.Logging;
using PerfectCup.Windows.Bluetooth;


namespace PerfectCup.Windows.Cli;

/// <summary>
/// Scriptable command-line head for PerfectCup with full UI feature parity over shared
/// <c>PerfectCup.Windows.Core</c>. Exit codes: 0 success, 1 command failed, 2 invalid arguments.
/// </summary>
internal static class CliApp
{
   internal const int Success = 0;
   internal const int Failure = 1;
   internal const int UsageError = 2;



   /// <summary>Parses <paramref name="args"/> and executes the requested Ember mug command.</summary>
   internal static async Task<int> RunAsync(
      string[] args,
      TextWriter output,
      TextWriter error,
      Func<bool, IEmberBluetoothTransport>? transportFactory = null,
      TimeProvider? time = null,
      Func<TimeSpan, Task>? delay = null)
   {
      ArgumentNullException.ThrowIfNull(args);
      ArgumentNullException.ThrowIfNull(output);
      ArgumentNullException.ThrowIfNull(error);

      if(args.Length == 0 || args[0] is "-h" or "--help" or "help")
      {
         output.WriteLine(Usage());
         return args.Length == 0 ? UsageError : Success;
      }

      Func<bool, IEmberBluetoothTransport> factory = transportFactory ?? CreateDefaultTransport;
      TimeProvider effectiveTime = time ?? TimeProvider.System;

      return args[0] switch
      {
         "--version" or "version" => PrintVersion(output),
         "scan" => await ScanAsync(args[1..], output, error, factory, effectiveTime),
         "pair" => await PairAsync(args[1..], output, error, factory, effectiveTime),
         "status" => await StatusAsync(args[1..], output, error, factory, effectiveTime),
         "set-temp" => await SetTempAsync(args[1..], output, error, factory, effectiveTime),
         "step-temp" => await StepTempAsync(args[1..], output, error, factory, effectiveTime),
         "heater-off" => await HeaterOffAsync(args[1..], output, error, factory, effectiveTime),
         "heater-on" => await HeaterOnAsync(args[1..], output, error, factory, effectiveTime),
         "presets" => Presets(args[1..], output, error),
         "apply-preset" => await ApplyPresetAsync(args[1..], output, error, factory, effectiveTime),
         "set-unit" => await SetUnitAsync(args[1..], output, error, factory, effectiveTime),
         "set-led" => await SetLedAsync(args[1..], output, error, factory, effectiveTime),
         "rename" => await RenameAsync(args[1..], output, error, factory, effectiveTime),
         "sync-clock" => await SyncClockAsync(args[1..], output, error, factory, effectiveTime),
         "claim-udsk" => await ClaimUdskAsync(args[1..], output, error, factory, effectiveTime),
         "read-raw" => await ReadRawAsync(args[1..], output, error, factory, effectiveTime),
         "write-raw" => await WriteRawAsync(args[1..], output, error, factory, effectiveTime),
         "battery-history" => await BatteryHistoryAsync(args[1..], output, error, factory, effectiveTime),
         "battery-test" => await BatteryTestAsync(args[1..], output, error, factory, effectiveTime, delay ?? Task.Delay),
         "settings" => Settings(args[1..], output, error),
         _ => Unknown(args[0], error),
      };
   }



   /// <summary>Returns CLI help text describing all commands and flags.</summary>
   internal static string Usage()
      => $"""
         {AppIdentity.Info.DisplayName} command line

         Usage:
           perfectcup-windows scan [--simulated]
           perfectcup-windows pair [--device <addr|name>] [--simulated]
           perfectcup-windows status [--json] [--include-identifiers] [--device <addr|name>] [--simulated]
           perfectcup-windows set-temp <value> [--unit c|f] [--device <addr|name>] [--simulated]
           perfectcup-windows step-temp <steps> [--device <addr|name>] [--simulated]
           perfectcup-windows heater-off [--device <addr|name>] [--simulated]
           perfectcup-windows heater-on [--device <addr|name>] [--simulated]
           perfectcup-windows presets
           perfectcup-windows apply-preset <name> [--device <addr|name>] [--simulated]
           perfectcup-windows set-unit <c|f> [--device <addr|name>] [--simulated]
           perfectcup-windows set-led <#RRGGBB> [--device <addr|name>] [--simulated]
           perfectcup-windows rename <name> [--device <addr|name>] [--simulated]
           perfectcup-windows sync-clock [--device <addr|name>] [--simulated]
           perfectcup-windows claim-udsk [--device <addr|name>] [--simulated]
           perfectcup-windows read-raw <uuid|name> [--device <addr|name>] [--simulated]
           perfectcup-windows write-raw <uuid|name> <hex> [--device <addr|name>] [--simulated]
           perfectcup-windows battery-history [--json] [--include-identifiers] [--device <addr|name>] [--simulated]
           perfectcup-windows battery-test [--reset] [--device <addr|name>] [--simulated]
           perfectcup-windows settings [--auto-reconnect true|false] [--notifications true|false] [--low-battery <0|5|10|15|20>]
           perfectcup-windows --version
           perfectcup-windows --help
         """;



   /// <summary>Selects <see cref="SimulatedEmberTransport"/> or the Windows BLE transport.</summary>
   private static IEmberBluetoothTransport CreateDefaultTransport(bool simulated)
      => simulated ? new SimulatedEmberTransport() : new WinRtEmberBluetoothTransport();



   /// <summary>Prints the display name and build version.</summary>
   private static int PrintVersion(TextWriter output)
   {
      output.WriteLine($"{AppIdentity.Info.DisplayName} {BuildVersion.Describe(Assembly.GetExecutingAssembly())}");
      return Success;
   }



   /// <summary>Discovers paired and nearby Ember mugs and prints each one.</summary>
   private static async Task<int> ScanAsync(
      string[] args,
      TextWriter output,
      TextWriter error,
      Func<bool, IEmberBluetoothTransport> factory,
      TimeProvider time)
   {
      if(!TryParseCommonArgs(args, allowDevice: false, allowJson: false, out CommonOptions opts, out List<string> remaining) || remaining.Count > 0)
      {
         error.WriteLine("Usage: perfectcup-windows scan [--simulated]");
         return UsageError;
      }

      await using EmberMugController controller = CreateController(factory(opts.Simulated), time);
      if(!await ScanForMugsAsync(controller, error))
      {
         return Failure;
      }

      if(controller.DiscoveredMugs.Count == 0)
      {
         output.WriteLine("No Ember mugs found.");
         return Success;
      }

      foreach(DiscoveredMug mug in controller.DiscoveredMugs)
      {
         output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"{mug.DisplayLabel} | {mug.ModelInfo.DisplayName} | RSSI {mug.Rssi} dBm | Paired: {mug.IsPaired}"));
      }

      return Success;
   }



   /// <summary>Attempts OS-level Bluetooth pairing with the selected Ember mug.</summary>
   private static async Task<int> PairAsync(
      string[] args,
      TextWriter output,
      TextWriter error,
      Func<bool, IEmberBluetoothTransport> factory,
      TimeProvider time)
   {
      if(!TryParseCommonArgs(args, allowDevice: true, allowJson: false, out CommonOptions opts, out List<string> remaining) || remaining.Count > 0)
      {
         error.WriteLine("Usage: perfectcup-windows pair [--device <addr|name>] [--simulated]");
         return UsageError;
      }

      await using EmberMugController controller = CreateController(factory(opts.Simulated), time);
      DiscoveredMug? mug = await ResolveTargetMugAsync(controller, opts.Device, requireUnambiguous: true, error);
      if(mug is null)
      {
         return Failure;
      }

      bool paired = await controller.PairAsync(mug.BluetoothAddress);
      (paired ? output : error).WriteLine(controller.StatusMessage);
      return paired ? Success : Failure;
   }



   /// <summary>Connects to the selected Ember mug and prints status or share-safe debug JSON.</summary>
   private static async Task<int> StatusAsync(
      string[] args,
      TextWriter output,
      TextWriter error,
      Func<bool, IEmberBluetoothTransport> factory,
      TimeProvider time)
   {
      if(!TryParseCommonArgs(args, allowDevice: true, allowJson: true, out CommonOptions opts, out List<string> remaining) || remaining.Count > 0)
      {
         error.WriteLine("Usage: perfectcup-windows status [--json] [--include-identifiers] [--device <addr|name>] [--simulated]");
         return UsageError;
      }

      await using EmberMugController controller = CreateController(factory(opts.Simulated), time);
      if(!await ConnectSelectedAsync(controller, opts.Device, requireUnambiguous: false, error))
      {
         return Failure;
      }

      if(!controller.LastRefreshSucceeded)
      {
         error.WriteLine(controller.StatusMessage);
         await controller.DisconnectAsync();
         return Failure;
      }

      if(opts.AsJson)
      {
         output.WriteLine(controller.BuildDebugJson(includeIdentifiers: opts.IncludeIdentifiers));
      }
      else
      {
         output.WriteLine($"{controller.ConsistentMugName} ({controller.ModelInfo.DisplayName})");
         output.WriteLine($"Current: {controller.CurrentTempDisplay} | Target: {controller.TargetTempDisplay} | Heater: {controller.HeaterStatusDisplay} | Liquid: {controller.LiquidSummaryDisplay}");
         output.WriteLine($"Battery charge: {controller.BatteryChargeDisplay} ({controller.BatteryCoasterDisplay}) | {controller.BatteryTemperatureDisplay} | Battery health: {controller.BatteryHealthStatus}");
         output.WriteLine($"Endurance: {controller.BatteryEndurance.HeadlineDisplay} | LED: {controller.LedColor.ToHex()} | Firmware: {controller.FirmwareDisplay}");
      }

      await controller.DisconnectAsync();
      return Success;
   }



   /// <summary>Sets the mug's target temperature in Celsius or Fahrenheit.</summary>
   private static async Task<int> SetTempAsync(
      string[] args,
      TextWriter output,
      TextWriter error,
      Func<bool, IEmberBluetoothTransport> factory,
      TimeProvider time)
   {
      if(!TryParseSetTempArgs(args, out double celsius, out CommonOptions opts, out string? parseError))
      {
         error.WriteLine(parseError);
         return UsageError;
      }

      if(celsius is not (>= TemperaturePreset.MinCelsius and <= TemperaturePreset.MaxCelsius))
      {
         error.WriteLine($"Target temperature must be between {TemperaturePreset.MinCelsius} and {TemperaturePreset.MaxCelsius} °C (120 to 145 °F).");
         return Failure;
      }

      await using EmberMugController controller = CreateController(factory(opts.Simulated), time);
      if(!await ConnectSelectedAsync(controller, opts.Device, requireUnambiguous: true, error))
      {
         return Failure;
      }

      MugCommandResult result = await controller.SetTargetTemperatureWithResultAsync(celsius);
      return await FinishWriteAsync(controller, result.Succeeded, output, error);
   }



   /// <summary>Steps the target temperature up or down in the mug's active unit.</summary>
   private static async Task<int> StepTempAsync(
      string[] args,
      TextWriter output,
      TextWriter error,
      Func<bool, IEmberBluetoothTransport> factory,
      TimeProvider time)
   {
      if(!TryParseCommonArgs(args, allowDevice: true, allowJson: false, out CommonOptions opts, out List<string> remaining)
         || remaining.Count != 1
         || !int.TryParse(remaining[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out int steps)
         || steps == 0)
      {
         error.WriteLine("Usage: perfectcup-windows step-temp <non-zero-steps> [--device <addr|name>] [--simulated]");
         return UsageError;
      }

      await using EmberMugController controller = CreateController(factory(opts.Simulated), time);
      if(!await ConnectSelectedAsync(controller, opts.Device, requireUnambiguous: true, error))
      {
         return Failure;
      }

      double nextCelsius = MugDashboardState.StepTargetCelsius(controller.TargetTempCelsius, steps, controller.TemperatureUnit);
      MugCommandResult result = await controller.SetTargetTemperatureWithResultAsync(nextCelsius);
      return await FinishWriteAsync(controller, result.Succeeded, output, error);
   }



   /// <summary>Turns the mug heater off.</summary>
   private static async Task<int> HeaterOffAsync(
      string[] args,
      TextWriter output,
      TextWriter error,
      Func<bool, IEmberBluetoothTransport> factory,
      TimeProvider time)
   {
      if(!TryParseCommonArgs(args, allowDevice: true, allowJson: false, out CommonOptions opts, out List<string> remaining) || remaining.Count > 0)
      {
         error.WriteLine("Usage: perfectcup-windows heater-off [--device <addr|name>] [--simulated]");
         return UsageError;
      }

      await using EmberMugController controller = CreateController(factory(opts.Simulated), time);
      if(!await ConnectSelectedAsync(controller, opts.Device, requireUnambiguous: true, error))
      {
         return Failure;
      }

      MugCommandResult result = await controller.SetTargetTemperatureWithResultAsync(0);
      return await FinishWriteAsync(controller, result.Succeeded, output, error);
   }



   /// <summary>Resumes heating at the mug's last active target temperature.</summary>
   private static async Task<int> HeaterOnAsync(
      string[] args,
      TextWriter output,
      TextWriter error,
      Func<bool, IEmberBluetoothTransport> factory,
      TimeProvider time)
   {
      if(!TryParseCommonArgs(args, allowDevice: true, allowJson: false, out CommonOptions opts, out List<string> remaining) || remaining.Count > 0)
      {
         error.WriteLine("Usage: perfectcup-windows heater-on [--device <addr|name>] [--simulated]");
         return UsageError;
      }

      await using EmberMugController controller = CreateController(factory(opts.Simulated), time);
      if(!await ConnectSelectedAsync(controller, opts.Device, requireUnambiguous: true, error))
      {
         return Failure;
      }

      MugCommandResult result = await controller.SetTargetTemperatureWithResultAsync(controller.LastActiveTargetCelsius);
      return await FinishWriteAsync(controller, result.Succeeded, output, error);
   }



   /// <summary>Lists saved drink temperature presets.</summary>
   private static int Presets(string[] args, TextWriter output, TextWriter error)
   {
      if(args.Length > 0)
      {
         error.WriteLine("Usage: perfectcup-windows presets");
         return UsageError;
      }

      AppSettings settings = AppIdentity.SettingsStore.Load();
      foreach(TemperaturePreset preset in settings.Presets)
      {
         output.WriteLine(string.Create(
            CultureInfo.InvariantCulture,
            $"{preset.Name} | {EmberProtocolCodec.FormatTemperature(preset.TemperatureCelsius, EmberTemperatureUnit.Fahrenheit)} / {EmberProtocolCodec.FormatTemperature(preset.TemperatureCelsius, EmberTemperatureUnit.Celsius)}"));
      }

      return Success;
   }



   /// <summary>Applies a named drink preset to the connected mug.</summary>
   private static async Task<int> ApplyPresetAsync(
      string[] args,
      TextWriter output,
      TextWriter error,
      Func<bool, IEmberBluetoothTransport> factory,
      TimeProvider time)
   {
      if(!TryParseCommonArgs(args, allowDevice: true, allowJson: false, out CommonOptions opts, out List<string> remaining) || remaining.Count != 1)
      {
         error.WriteLine("Usage: perfectcup-windows apply-preset <name> [--device <addr|name>] [--simulated]");
         return UsageError;
      }

      AppSettings settings = AppIdentity.SettingsStore.Load();
      TemperaturePreset? preset = settings.Presets.FirstOrDefault(item => string.Equals(item.Name, remaining[0], StringComparison.OrdinalIgnoreCase));
      if(preset is null)
      {
         error.WriteLine($"Preset '{remaining[0]}' not found. Run 'perfectcup-windows presets' to list available presets.");
         return Failure;
      }

      await using EmberMugController controller = CreateController(factory(opts.Simulated), time);
      if(!await ConnectSelectedAsync(controller, opts.Device, requireUnambiguous: true, error))
      {
         return Failure;
      }

      MugCommandResult result = await controller.SetTargetTemperatureWithResultAsync(preset.TemperatureCelsius);
      return await FinishWriteAsync(controller, result.Succeeded, output, error);
   }



   /// <summary>Switches the mug's temperature display unit.</summary>
   private static async Task<int> SetUnitAsync(
      string[] args,
      TextWriter output,
      TextWriter error,
      Func<bool, IEmberBluetoothTransport> factory,
      TimeProvider time)
   {
      if(!TryParseCommonArgs(args, allowDevice: true, allowJson: false, out CommonOptions opts, out List<string> remaining) || remaining.Count != 1)
      {
         error.WriteLine("Usage: perfectcup-windows set-unit <c|f> [--device <addr|name>] [--simulated]");
         return UsageError;
      }

      EmberTemperatureUnit? unit = remaining[0].ToUpperInvariant() switch
      {
         "C" or "CELSIUS" => EmberTemperatureUnit.Celsius,
         "F" or "FAHRENHEIT" => EmberTemperatureUnit.Fahrenheit,
         _ => null,
      };
      if(unit is null)
      {
         error.WriteLine("Unit must be 'c' or 'f'.");
         return UsageError;
      }

      await using EmberMugController controller = CreateController(factory(opts.Simulated), time);
      if(!await ConnectSelectedAsync(controller, opts.Device, requireUnambiguous: true, error))
      {
         return Failure;
      }

      MugCommandResult result = await controller.SetTemperatureUnitWithResultAsync(unit.Value);
      return await FinishWriteAsync(controller, result.Succeeded, output, error);
   }



   /// <summary>Sets the mug's LED RGBA colour.</summary>
   private static async Task<int> SetLedAsync(
      string[] args,
      TextWriter output,
      TextWriter error,
      Func<bool, IEmberBluetoothTransport> factory,
      TimeProvider time)
   {
      if(!TryParseCommonArgs(args, allowDevice: true, allowJson: false, out CommonOptions opts, out List<string> remaining) || remaining.Count != 1)
      {
         error.WriteLine("Usage: perfectcup-windows set-led <#RRGGBB> [--device <addr|name>] [--simulated]");
         return UsageError;
      }

      if(!EmberLedColor.TryParseHex(remaining[0], out EmberLedColor color))
      {
         error.WriteLine($"Invalid hex colour '{remaining[0]}'. Expected #RRGGBB or #RRGGBBAA.");
         return UsageError;
      }

      await using EmberMugController controller = CreateController(factory(opts.Simulated), time);
      if(!await ConnectSelectedAsync(controller, opts.Device, requireUnambiguous: true, error))
      {
         return Failure;
      }

      MugCommandResult result = await controller.SetLedColorWithResultAsync(color);
      return await FinishWriteAsync(controller, result.Succeeded, output, error);
   }



   /// <summary>Renames the mug after validating the 1..16 character ASCII allowlist.</summary>
   private static async Task<int> RenameAsync(
      string[] args,
      TextWriter output,
      TextWriter error,
      Func<bool, IEmberBluetoothTransport> factory,
      TimeProvider time)
   {
      if(!TryParseCommonArgs(args, allowDevice: true, allowJson: false, out CommonOptions opts, out List<string> remaining) || remaining.Count != 1)
      {
         error.WriteLine("Usage: perfectcup-windows rename <name> [--device <addr|name>] [--simulated]");
         return UsageError;
      }

      if(!EmberProtocolCodec.IsValidMugName(remaining[0]))
      {
         error.WriteLine("Mug name must be 1 to 16 allowed ASCII characters.");
         return Failure;
      }

      await using EmberMugController controller = CreateController(factory(opts.Simulated), time);
      if(!await ConnectSelectedAsync(controller, opts.Device, requireUnambiguous: true, error))
      {
         return Failure;
      }

      await controller.SetMugNameAsync(remaining[0]);
      return await FinishWriteAsync(controller, controller.LastWriteSucceeded, output, error);
   }



   /// <summary>Synchronizes the mug clock and timezone with the host PC.</summary>
   private static async Task<int> SyncClockAsync(
      string[] args,
      TextWriter output,
      TextWriter error,
      Func<bool, IEmberBluetoothTransport> factory,
      TimeProvider time)
   {
      if(!TryParseCommonArgs(args, allowDevice: true, allowJson: false, out CommonOptions opts, out List<string> remaining) || remaining.Count > 0)
      {
         error.WriteLine("Usage: perfectcup-windows sync-clock [--device <addr|name>] [--simulated]");
         return UsageError;
      }

      await using EmberMugController controller = CreateController(factory(opts.Simulated), time);
      if(!await ConnectSelectedAsync(controller, opts.Device, requireUnambiguous: true, error))
      {
         return Failure;
      }

      await controller.SyncDateTimeAsync();
      return await FinishWriteAsync(controller, controller.LastWriteSucceeded, output, error);
   }



   /// <summary>Writes a fresh random UDSK to authorize write operations on an unclaimed mug.</summary>
   private static async Task<int> ClaimUdskAsync(
      string[] args,
      TextWriter output,
      TextWriter error,
      Func<bool, IEmberBluetoothTransport> factory,
      TimeProvider time)
   {
      if(!TryParseCommonArgs(args, allowDevice: true, allowJson: false, out CommonOptions opts, out List<string> remaining) || remaining.Count > 0)
      {
         error.WriteLine("Usage: perfectcup-windows claim-udsk [--device <addr|name>] [--simulated]");
         return UsageError;
      }

      await using EmberMugController controller = CreateController(factory(opts.Simulated), time);
      if(!await ConnectSelectedAsync(controller, opts.Device, requireUnambiguous: true, error))
      {
         return Failure;
      }

      await controller.ClaimMugUdskAsync();
      bool succeeded = controller.StatusMessage.StartsWith("Wrote new UDSK", StringComparison.Ordinal);
      return await FinishWriteAsync(controller, succeeded, output, error);
   }



   /// <summary>Reads a single raw GATT characteristic (redacting DSK and UDSK).</summary>
   private static async Task<int> ReadRawAsync(
      string[] args,
      TextWriter output,
      TextWriter error,
      Func<bool, IEmberBluetoothTransport> factory,
      TimeProvider time)
   {
      if(!TryParseCommonArgs(args, allowDevice: true, allowJson: false, out CommonOptions opts, out List<string> remaining)
         || remaining.Count != 1
         || !TryResolveCharacteristic(remaining[0], out Guid uuid))
      {
         error.WriteLine("Usage: perfectcup-windows read-raw <uuid|name> [--device <addr|name>] [--simulated]");
         return UsageError;
      }

      await using EmberMugController controller = CreateController(factory(opts.Simulated), time);
      if(!await ConnectSelectedAsync(controller, opts.Device, requireUnambiguous: false, error))
      {
         return Failure;
      }

      string? hex = await controller.ReadRawCharacteristicAsync(uuid);
      await controller.DisconnectAsync();
      if(hex is null)
      {
         error.WriteLine(controller.StatusMessage);
         return Failure;
      }

      bool isSecret = uuid == EmberUuids.Dsk || uuid == EmberUuids.Udsk;
      output.WriteLine($"{EmberUuids.GetCharacteristicName(uuid)}: {(isSecret ? "[REDACTED]" : hex)}");
      return Success;
   }



   /// <summary>Writes validated hex bytes to a raw GATT characteristic.</summary>
   private static async Task<int> WriteRawAsync(
      string[] args,
      TextWriter output,
      TextWriter error,
      Func<bool, IEmberBluetoothTransport> factory,
      TimeProvider time)
   {
      if(!TryParseCommonArgs(args, allowDevice: true, allowJson: false, out CommonOptions opts, out List<string> remaining)
         || remaining.Count != 2
         || !TryResolveCharacteristic(remaining[0], out Guid uuid))
      {
         error.WriteLine("Usage: perfectcup-windows write-raw <uuid|name> <hex> [--device <addr|name>] [--simulated]");
         return UsageError;
      }

      await using EmberMugController controller = CreateController(factory(opts.Simulated), time);
      if(!await ConnectSelectedAsync(controller, opts.Device, requireUnambiguous: true, error))
      {
         return Failure;
      }

      bool ok = await controller.WriteRawCharacteristicHexAsync(uuid, remaining[1]);
      return await FinishWriteAsync(controller, ok, output, error);
   }



   /// <summary>Prints persisted heating endurance history and baseline summary for the connected mug.</summary>
   private static async Task<int> BatteryHistoryAsync(
      string[] args,
      TextWriter output,
      TextWriter error,
      Func<bool, IEmberBluetoothTransport> factory,
      TimeProvider time)
   {
      if(!TryParseCommonArgs(args, allowDevice: true, allowJson: true, out CommonOptions opts, out List<string> remaining) || remaining.Count > 0)
      {
         error.WriteLine("Usage: perfectcup-windows battery-history [--json] [--include-identifiers] [--device <addr|name>] [--simulated]");
         return UsageError;
      }

      await using EmberMugController controller = CreateController(factory(opts.Simulated), time);
      if(!await ConnectSelectedAsync(controller, opts.Device, requireUnambiguous: false, error))
      {
         return Failure;
      }

      if(opts.AsJson)
      {
         output.WriteLine(controller.BuildDebugJson(includeIdentifiers: opts.IncludeIdentifiers));
      }
      else
      {
         BatteryEnduranceSummary summary = controller.BatteryEndurance;
         output.WriteLine($"{controller.ConsistentMugName} — Battery Health & Endurance");
         output.WriteLine($"Battery charge: {controller.BatteryChargeDisplay} ({controller.BatteryCoasterDisplay}) | {controller.BatteryTemperatureDisplay}");
         output.WriteLine($"Hardware battery health: {summary.HardwareHealthStatus}");
         output.WriteLine($"Observed endurance: {summary.HeadlineDisplay}");
         output.WriteLine(summary.DetailDisplay);
      }

      await controller.DisconnectAsync();
      return Success;
   }



   /// <summary>Arms a Guided Battery Endurance Calibration run or resets stored endurance history for the mug.</summary>
   private static async Task<int> BatteryTestAsync(
      string[] args,
      TextWriter output,
      TextWriter error,
      Func<bool, IEmberBluetoothTransport> factory,
      TimeProvider time,
      Func<TimeSpan, Task> delay)
   {
      bool reset = false;
      var filtered = new List<string>();
      foreach(string arg in args)
      {
         if(string.Equals(arg, "--reset", StringComparison.Ordinal))
         {
            reset = true;
         }
         else
         {
            filtered.Add(arg);
         }
      }

      if(!TryParseCommonArgs([.. filtered], allowDevice: true, allowJson: false, out CommonOptions opts, out List<string> remaining) || remaining.Count > 0)
      {
         error.WriteLine("Usage: perfectcup-windows battery-test [--reset] [--device <addr|name>] [--simulated]");
         return UsageError;
      }

      await using EmberMugController controller = CreateController(factory(opts.Simulated), time);
      if(!await ConnectSelectedAsync(controller, opts.Device, requireUnambiguous: true, error))
      {
         return Failure;
      }

      if(reset)
      {
         bool saved = controller.ResetBatteryEnduranceHistory();
         (saved ? output : error).WriteLine(controller.StatusMessage);
         return saved ? Success : Failure;
      }

      if(!await controller.StartGuidedCalibrationAsync())
      {
         error.WriteLine(controller.StatusMessage);
         return Failure;
      }

      output.WriteLine(controller.GuidedCalibrationMessage);
      if(opts.Simulated)
      {
         return Success;
      }

      while(controller.GuidedCalibrationState is GuidedCalibrationState.WaitingForPrep or GuidedCalibrationState.Running)
      {
         await delay(TimeSpan.FromSeconds(15));
         await controller.RefreshAllCharacteristicsAsync();
         if(!controller.IsConnected || !controller.LastBatteryReadSucceeded)
         {
            error.WriteLine("Lost battery telemetry during calibration.");
            return Failure;
         }

         output.WriteLine(controller.GuidedCalibrationMessage);
      }

      return controller.GuidedCalibrationState == GuidedCalibrationState.Completed ? Success : Failure;
   }



   /// <summary>Displays or updates persisted PerfectCup preferences.</summary>
   private static int Settings(string[] args, TextWriter output, TextWriter error)
   {
      AppSettings settings = AppIdentity.SettingsStore.Load();
      bool changed = false;

      for(int index = 0; index < args.Length; index++)
      {
         if(string.Equals(args[index], "--auto-reconnect", StringComparison.Ordinal) && index + 1 < args.Length && bool.TryParse(args[++index], out bool reconnect))
         {
            settings.AutoReconnect = reconnect;
            changed = true;
         }
         else if(string.Equals(args[index], "--notifications", StringComparison.Ordinal) && index + 1 < args.Length && bool.TryParse(args[++index], out bool notifications))
         {
            settings.NotificationsEnabled = notifications;
            changed = true;
         }
         else if(string.Equals(args[index], "--low-battery", StringComparison.Ordinal) && index + 1 < args.Length
            && int.TryParse(args[++index], NumberStyles.Integer, CultureInfo.InvariantCulture, out int threshold)
            && threshold is 0 or 5 or 10 or 15 or 20)
         {
            settings.LowBatteryAlertThreshold = threshold;
            changed = true;
         }
         else
         {
            error.WriteLine("Usage: perfectcup-windows settings [--auto-reconnect true|false] [--notifications true|false] [--low-battery <0|5|10|15|20>]");
            return UsageError;
         }
      }

      if(changed && !AppIdentity.SettingsStore.Save(settings))
      {
         error.WriteLine("Could not save settings.");
         return Failure;
      }

      output.WriteLine($"AutoReconnect: {settings.AutoReconnect}");
      output.WriteLine($"NotificationsEnabled: {settings.NotificationsEnabled}");
      output.WriteLine(string.Create(CultureInfo.InvariantCulture, $"LowBatteryAlertThreshold: {settings.LowBatteryAlertThreshold}%"));
      return Success;
   }



   /// <summary>Propagates the write outcome before disconnect clears the status.</summary>
   private static async Task<int> FinishWriteAsync(EmberMugController controller, bool succeeded, TextWriter output, TextWriter error)
   {
      (succeeded ? output : error).WriteLine(controller.StatusMessage);
      await controller.DisconnectAsync();
      return succeeded ? Success : Failure;
   }



   /// <summary>Collects a bounded scan and preserves adapter failures.</summary>
   private static async Task<bool> ScanForMugsAsync(EmberMugController controller, TextWriter error)
   {
      await controller.StartScanAsync();
      if(!controller.IsScanning)
      {
         error.WriteLine(controller.StatusMessage);
         return false;
      }

      await controller.StopScanAsync();
      return true;
   }



   /// <summary>Parses set-temp positional value and optional --unit, --device, and --simulated flags.</summary>
   private static bool TryParseSetTempArgs(string[] args, out double celsius, out CommonOptions opts, out string? error)
   {
      celsius = 0;
      opts = default;
      error = null;
      bool fahrenheit = false;
      var filtered = new List<string>();

      for(int index = 0; index < args.Length; index++)
      {
         if(string.Equals(args[index], "--unit", StringComparison.Ordinal) && index + 1 < args.Length)
         {
            string unitArg = args[++index];
            if(string.Equals(unitArg, "f", StringComparison.OrdinalIgnoreCase))
            {
               fahrenheit = true;
            }
            else if(!string.Equals(unitArg, "c", StringComparison.OrdinalIgnoreCase))
            {
               error = "Unit must be 'c' or 'f'.";
               return false;
            }
         }
         else
         {
            filtered.Add(args[index]);
         }
      }

      if(!TryParseCommonArgs([.. filtered], allowDevice: true, allowJson: false, out opts, out List<string> remaining)
         || remaining.Count != 1
         || !double.TryParse(remaining[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed)
         || !double.IsFinite(parsed))
      {
         error = "Usage: perfectcup-windows set-temp <value> [--unit c|f] [--device <addr|name>] [--simulated]";
         return false;
      }

      celsius = fahrenheit && parsed is >= 120 and <= 145
         ? MugDashboardState.DisplayValueToTargetCelsius(parsed, EmberTemperatureUnit.Fahrenheit)
         : fahrenheit ? double.NaN : parsed;
      return true;
   }



   /// <summary>Parses common CLI flags (--simulated, --device, --json, --include-identifiers) alongside positional arguments.</summary>
   private static bool TryParseCommonArgs(
      string[] args,
      bool allowDevice,
      bool allowJson,
      out CommonOptions options,
      out List<string> remaining)
   {
      bool simulated = false;
      bool asJson = false;
      bool includeIdentifiers = false;
      string? device = null;
      remaining = [];
      options = default;

      for(int index = 0; index < args.Length; index++)
      {
         string arg = args[index];
         if(string.Equals(arg, "--simulated", StringComparison.Ordinal))
         {
            simulated = true;
         }
         else if(allowDevice && string.Equals(arg, "--device", StringComparison.Ordinal) && index + 1 < args.Length)
         {
            device = args[++index];
         }
         else if(allowJson && string.Equals(arg, "--json", StringComparison.Ordinal))
         {
            asJson = true;
         }
         else if(allowJson && string.Equals(arg, "--include-identifiers", StringComparison.Ordinal))
         {
            includeIdentifiers = true;
         }
         else if(arg.StartsWith("--", StringComparison.Ordinal))
         {
            return false;
         }
         else
         {
            remaining.Add(arg);
         }
      }

      options = new CommonOptions(simulated, asJson, includeIdentifiers, device);
      return true;
   }



   /// <summary>Resolves a characteristic by full GUID, short 4-hex ID, or friendly enum name.</summary>
   private static bool TryResolveCharacteristic(string token, out Guid uuid)
   {
      if(Guid.TryParse(token, out uuid))
      {
         return true;
      }

      if(Enum.TryParse(token, ignoreCase: true, out EmberCharacteristicKind kind) && Enum.IsDefined(kind))
      {
         uuid = EmberUuids.ForCharacteristic(kind);
         return true;
      }

      string trimmed = token.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? token[2..] : token;
      if(ushort.TryParse(trimmed, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ushort shortId)
         && Enum.IsDefined((EmberCharacteristicKind)shortId))
      {
         uuid = EmberUuids.ForCharacteristic((EmberCharacteristicKind)shortId);
         return true;
      }

      uuid = Guid.Empty;
      return false;
   }



   /// <summary>Creates a headless <see cref="EmberMugController"/> isolated from desktop alert suppression state.</summary>
   private static EmberMugController CreateController(IEmberBluetoothTransport transport, TimeProvider time)
      => new(transport, AppIdentity.SettingsStore.Load(), AppIdentity.SettingsStore, new NullActivityLog(), time, persistAlertState: false);



   /// <summary>Discovers paired/nearby mugs and resolves an unambiguous target mug.</summary>
   private static async Task<DiscoveredMug?> ResolveTargetMugAsync(
      EmberMugController controller,
      string? deviceFilter,
      bool requireUnambiguous,
      TextWriter error)
   {
      await controller.LoadPairedDevicesAsync();
      if(controller.DiscoveredMugs.Count == 0 && !await ScanForMugsAsync(controller, error))
      {
         return null;
      }

      if(controller.DiscoveredMugs.Count == 0)
      {
         error.WriteLine("No Ember mug found. Ensure your mug is powered on and paired, or pass --simulated.");
         return null;
      }

      if(!string.IsNullOrWhiteSpace(deviceFilter))
      {
         string normalized = deviceFilter.Replace(":", "", StringComparison.Ordinal).Replace("-", "", StringComparison.Ordinal);
         DiscoveredMug? match = controller.DiscoveredMugs.FirstOrDefault(mug =>
            string.Equals(mug.AddressText.Replace(":", "", StringComparison.Ordinal), normalized, StringComparison.OrdinalIgnoreCase)
            || mug.LocalName.Contains(deviceFilter, StringComparison.OrdinalIgnoreCase));
         if(match is null)
         {
            error.WriteLine($"No Ember mug matching '{deviceFilter}' was found.");
         }

         return match;
      }

      if(requireUnambiguous && controller.DiscoveredMugs.Count > 1)
      {
         error.WriteLine("Multiple Ember mugs found. Specify --device <address-or-name> to choose which mug to modify.");
         return null;
      }

      return controller.DiscoveredMugs[0];
   }



   /// <summary>Resolves the requested mug and connects directly without silently falling back to another device.</summary>
   private static async Task<bool> ConnectSelectedAsync(
      EmberMugController controller,
      string? deviceFilter,
      bool requireUnambiguous,
      TextWriter error)
   {
      DiscoveredMug? target = await ResolveTargetMugAsync(controller, deviceFilter, requireUnambiguous, error);
      if(target is null)
      {
         return false;
      }

      await controller.ConnectAsync(target.BluetoothAddress);
      if(!controller.IsConnected)
      {
         error.WriteLine(controller.StatusMessage);
         return false;
      }

      return true;
   }



   /// <summary>Reports an unrecognized command.</summary>
   private static int Unknown(string command, TextWriter error)
   {
      error.WriteLine($"Unknown command '{command}'. Run 'perfectcup-windows --help'.");
      return UsageError;
   }



   private readonly record struct CommonOptions(bool Simulated, bool AsJson, bool IncludeIdentifiers, string? Device);



   /// <summary>No-op activity log keeping CLI execution clean of file side effects.</summary>
   internal sealed class NullActivityLog : IActivityLog
   {
      public string LogDirectory => "";

      public string CurrentLogFilePath => "";

      public void Info(string message)
      {
      }

      public void Warning(string message)
      {
      }

      public void Error(string message, Exception? exception = null)
      {
      }
   }
}

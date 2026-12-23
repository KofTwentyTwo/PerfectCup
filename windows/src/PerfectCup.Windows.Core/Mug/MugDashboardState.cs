/*
 * Copyright (c) 2026 James Maes
 * SPDX-License-Identifier: MIT
 */

using System.Globalization;
using PerfectCup.Windows.Core.Ember;


namespace PerfectCup.Windows.Core.Mug;

/// <summary>
/// Pure, UI-free presentation helpers shared by both the WinUI desktop window and the CLI.
/// Keeps all formatting, naming consistency, heater status separation, and accessible summaries
/// inside <c>PerfectCup.Windows.Core</c> under the 100% coverage gate.
/// </summary>
public static class MugDashboardState
{
   /// <summary>Resolves one consistent mug name across the header, cards, and CLI output.</summary>
   public static string ConsistentMugName(string mugName, string? discoveredName, EmberModelInfo modelInfo)
   {
      if(!string.IsNullOrWhiteSpace(mugName))
      {
         return mugName.Trim();
      }

      if(!string.IsNullOrWhiteSpace(discoveredName))
      {
         return discoveredName.Trim();
      }

      if(modelInfo.Model != EmberDeviceModel.Unknown)
      {
         return modelInfo.DisplayName;
      }

      return "Ember Mug";
   }



   /// <summary>Returns whether the mug heater currently has an active target temperature.</summary>
   public static bool IsHeaterOn(double? targetTempCelsius) => targetTempCelsius is > 0;



   /// <summary>Returns a clear heater status badge label separate from heater action buttons.</summary>
   public static string FormatHeaterStatus(double? targetTempCelsius, EmberLiquidState liquidState)
   {
      if(targetTempCelsius is null)
      {
         return "Unknown";
      }

      if(targetTempCelsius <= 0)
      {
         return "Heater Off";
      }

      return liquidState switch
      {
         EmberLiquidState.Heating => "Heating",
         EmberLiquidState.TargetTemperature => "Maintaining Target",
         EmberLiquidState.Cooling => "Cooling to Target",
         EmberLiquidState.Empty => "Standby (Empty)",
         EmberLiquidState.Filling => "Filling",
         _ => "Heater Armed",
      };
   }



   /// <summary>Returns the primary heater command button label opposite the current heater state.</summary>
   public static string FormatHeaterActionLabel(double? targetTempCelsius)
      => IsHeaterOn(targetTempCelsius) ? "Turn Heater Off" : "Resume Heating";



   /// <summary>Formats a temperature preset label including its target temperature in the active unit.</summary>
   public static string FormatPresetLabel(TemperaturePreset preset, EmberTemperatureUnit unit)
   {
      ArgumentNullException.ThrowIfNull(preset);
      string temp = EmberProtocolCodec.FormatTemperature(preset.TemperatureCelsius, unit);
      return $"{preset.Name} · {temp}";
   }



   /// <summary>Returns the bounded target temperature range and step size for the active display unit.</summary>
   public static (double Min, double Max, double Step) GetTargetRange(EmberTemperatureUnit unit)
      => unit == EmberTemperatureUnit.Fahrenheit
         ? (120.2, 145.4, 1.0)
         : (TemperaturePreset.MinCelsius, TemperaturePreset.MaxCelsius, 0.5);



   /// <summary>Converts a Celsius target into the active display unit, or returns the default when heater is off.</summary>
   public static double TargetToDisplayValue(double? targetTempCelsius, EmberTemperatureUnit unit)
   {
      double celsius = targetTempCelsius is > 0
         ? Math.Clamp(targetTempCelsius.Value, TemperaturePreset.MinCelsius, TemperaturePreset.MaxCelsius)
         : TemperaturePreset.DefaultCelsius;
      return unit == EmberTemperatureUnit.Fahrenheit
         ? Math.Round(EmberProtocolCodec.CelsiusToFahrenheit(celsius), 1)
         : Math.Round(celsius, 1);
   }



   /// <summary>Converts a user-entered display temperature back into clamped Celsius.</summary>
   public static double DisplayValueToTargetCelsius(double displayValue, EmberTemperatureUnit unit)
   {
      double celsius = unit == EmberTemperatureUnit.Fahrenheit
         ? EmberProtocolCodec.FahrenheitToCelsius(displayValue)
         : displayValue;
      return Math.Clamp(Math.Round(celsius, 2), TemperaturePreset.MinCelsius, TemperaturePreset.MaxCelsius);
   }



   /// <summary>Steps a target temperature up or down by one display increment (1°F or 0.5°C), clamped to valid mug bounds.</summary>
   public static double StepTargetCelsius(double? currentTargetCelsius, int steps, EmberTemperatureUnit unit)
   {
      double baseline = currentTargetCelsius is > 0 ? currentTargetCelsius.Value : TemperaturePreset.DefaultCelsius;
      if(steps == 0)
      {
         return Math.Clamp(Math.Round(baseline, 2), TemperaturePreset.MinCelsius, TemperaturePreset.MaxCelsius);
      }

      double nextCelsius = unit == EmberTemperatureUnit.Fahrenheit
         ? EmberProtocolCodec.FahrenheitToCelsius(TargetToDisplayValue(baseline, unit) + steps)
         : baseline + (steps * 0.5);
      return Math.Clamp(Math.Round(nextCelsius, 2), TemperaturePreset.MinCelsius, TemperaturePreset.MaxCelsius);
   }



   /// <summary>Formats battery charge percentage separately from liquid level and battery temperature.</summary>
   public static string FormatBatteryCharge(EmberBatteryInfo? battery)
      => battery is { } info ? string.Create(CultureInfo.InvariantCulture, $"{info.Percent}%") : "--";



   /// <summary>Formats coaster / charging base status.</summary>
   public static string FormatCoasterState(EmberBatteryInfo? battery)
      => battery is { } info ? (info.OnChargingBase ? "On Coaster" : "On Battery") : "--";



   /// <summary>Formats battery temperature explicitly labeled so it is never confused with drink temperature.</summary>
   public static string FormatBatteryTemperature(EmberBatteryInfo? battery, EmberTemperatureUnit unit)
      => battery?.TemperatureCelsius is { } temp
         ? $"Battery temperature: {EmberProtocolCodec.FormatTemperature(temp, unit)}"
         : "Battery temperature: --";



   /// <summary>Formats liquid level separately from battery percentage.</summary>
   public static string FormatLiquidSummary(int? liquidLevelPercent, EmberLiquidState liquidState)
   {
      if(liquidState == EmberLiquidState.Empty)
      {
         return "Empty (0%)";
      }

      if(liquidLevelPercent is { } percent)
      {
         return string.Create(CultureInfo.InvariantCulture, $"{percent}% · {EmberProtocolCodec.FormatLiquidState(liquidState)}");
      }

      return EmberProtocolCodec.FormatLiquidState(liquidState);
   }



   /// <summary>Formats a concise human-readable relative freshness label for the header.</summary>
   public static string FormatLastUpdated(DateTimeOffset? lastSyncUtc, DateTimeOffset nowUtc)
   {
      if(lastSyncUtc is null)
      {
         return "Not synced yet";
      }

      TimeSpan age = nowUtc - lastSyncUtc.Value;
      if(age.TotalSeconds < 5)
      {
         return "Updated just now";
      }

      if(age.TotalSeconds < 60)
      {
         return string.Create(CultureInfo.InvariantCulture, $"Updated {(int)age.TotalSeconds}s ago");
      }

      return string.Create(CultureInfo.InvariantCulture, $"Updated {(int)age.TotalMinutes}m ago");
   }



   /// <summary>Builds a concise accessible text summary of the session telemetry chart.</summary>
   public static string FormatChartAccessibleSummary(IReadOnlyList<MugTelemetrySample> samples, EmberTemperatureUnit unit)
   {
      ArgumentNullException.ThrowIfNull(samples);
      if(samples.Count == 0)
      {
         return "No session telemetry samples yet. Connect a mug to record temperature and battery history.";
      }

      double[] temps = [.. samples.Where(s => s.CurrentTempCelsius.HasValue).Select(s => s.CurrentTempCelsius!.Value)];
      int[] batteries = [.. samples.Where(s => s.BatteryPercent.HasValue).Select(s => s.BatteryPercent!.Value)];

      string tempPart = temps.Length > 0
         ? string.Create(
            CultureInfo.InvariantCulture,
            $"Drink temp {EmberProtocolCodec.FormatTemperature(temps[^1], unit)} (range {EmberProtocolCodec.FormatTemperature(temps.Min(), unit)}–{EmberProtocolCodec.FormatTemperature(temps.Max(), unit)})")
         : "Drink temp unavailable";

      string batteryPart = batteries.Length > 0
         ? string.Create(CultureInfo.InvariantCulture, $"Battery {batteries[0]}% → {batteries[^1]}%")
         : "Battery unavailable";

      return string.Create(CultureInfo.InvariantCulture, $"{samples.Count} sample(s) · {tempPart} · {batteryPart}");
   }
}

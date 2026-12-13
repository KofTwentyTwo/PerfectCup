/*
 * Copyright (c) 2026 James Maes
 * SPDX-License-Identifier: MIT
 */

namespace PerfectCup.Windows.Core.Mug;

/// <summary>One completed, validated off-coaster heating endurance trial for a specific Ember mug.</summary>
public sealed class BatteryEnduranceTrial
{
   /// <summary>Stable per-mug identifier (formatted Bluetooth address or mug key).</summary>
   public string MugKey { get; set; } = "";

   /// <summary>Mug display name captured at the time of the trial.</summary>
   public string MugName { get; set; } = "";

   /// <summary>Whether the trial was passively observed or run via Guided Calibration.</summary>
   public BatteryEnduranceTrialKind Kind { get; set; }

   /// <summary>UTC timestamp when off-coaster heating began.</summary>
   public DateTimeOffset StartedUtc { get; set; }

   /// <summary>UTC timestamp when the trial completed.</summary>
   public DateTimeOffset EndedUtc { get; set; }

   /// <summary>Elapsed heating duration in minutes.</summary>
   public double DurationMinutes { get; set; }

   /// <summary>Target drink temperature in degrees Celsius held during the trial.</summary>
   public double TargetTempCelsius { get; set; }

   /// <summary>Battery percentage at the start of the trial.</summary>
   public int StartBatteryPercent { get; set; }

   /// <summary>Battery percentage when the trial completed.</summary>
   public int EndBatteryPercent { get; set; }

   /// <summary>Peak observed battery temperature in Celsius during the trial, if reported.</summary>
   public double? PeakBatteryTempCelsius { get; set; }



   /// <summary>Clamps persisted values to safe bounds after deserialization.</summary>
   public void Sanitize()
   {
      MugKey ??= "";
      MugName ??= "";
      DurationMinutes = double.IsFinite(DurationMinutes) ? Math.Clamp(DurationMinutes, 0.0, 1440.0) : 0.0;
      TargetTempCelsius = double.IsFinite(TargetTempCelsius)
         ? Math.Clamp(TargetTempCelsius, TemperaturePreset.MinCelsius, TemperaturePreset.MaxCelsius)
         : TemperaturePreset.DefaultCelsius;
      StartBatteryPercent = Math.Clamp(StartBatteryPercent, 0, 100);
      EndBatteryPercent = Math.Clamp(EndBatteryPercent, 0, 100);
      if(PeakBatteryTempCelsius is { } peak && (!double.IsFinite(peak) || peak <= 0.0 || peak >= 100.0))
      {
         PeakBatteryTempCelsius = null;
      }
   }
}

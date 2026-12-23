/*
 * Copyright (c) 2026 James Maes
 * SPDX-License-Identifier: MIT
 */

using PerfectCup.Windows.Core.Ember;
using PerfectCup.Windows.Core.Mug;


namespace PerfectCup.Windows.Core.Tests;

/// <summary>Unit tests for the shared UI/CLI presentation helpers in <see cref="MugDashboardState"/>.</summary>
public sealed class MugDashboardStateTests
{
   /// <summary>ConsistentMugName prefers configured name, then discovered name, then model, then fallback.</summary>
   [Fact]
   public void ConsistentMugName_FollowsPriorityOrder()
   {
      var mug2 = new EmberModelInfo(EmberDeviceModel.Mug2FourteenOz, EmberDeviceColour.White);
      Assert.Equal("White", MugDashboardState.ConsistentMugName(" White ", "Discovered", mug2));
      Assert.Equal("Discovered", MugDashboardState.ConsistentMugName("", " Discovered ", mug2));
      Assert.Equal(mug2.DisplayName, MugDashboardState.ConsistentMugName("", null, mug2));
      Assert.Equal("Ember Mug", MugDashboardState.ConsistentMugName("", "", EmberModelInfo.Unknown));
   }



   /// <summary>Heater status and heater command labels stay cleanly separated across all states.</summary>
   [Fact]
   public void HeaterStatusAndActionLabels_CoverAllStates()
   {
      Assert.False(MugDashboardState.IsHeaterOn(null));
      Assert.False(MugDashboardState.IsHeaterOn(0));
      Assert.True(MugDashboardState.IsHeaterOn(55));

      Assert.Equal("Unknown", MugDashboardState.FormatHeaterStatus(null, EmberLiquidState.Heating));
      Assert.Equal("Heater Off", MugDashboardState.FormatHeaterStatus(0, EmberLiquidState.Cooling));
      Assert.Equal("Heating", MugDashboardState.FormatHeaterStatus(55, EmberLiquidState.Heating));
      Assert.Equal("Maintaining Target", MugDashboardState.FormatHeaterStatus(55, EmberLiquidState.TargetTemperature));
      Assert.Equal("Cooling to Target", MugDashboardState.FormatHeaterStatus(55, EmberLiquidState.Cooling));
      Assert.Equal("Standby (Empty)", MugDashboardState.FormatHeaterStatus(55, EmberLiquidState.Empty));
      Assert.Equal("Filling", MugDashboardState.FormatHeaterStatus(55, EmberLiquidState.Filling));
      Assert.Equal("Heater Armed", MugDashboardState.FormatHeaterStatus(55, EmberLiquidState.Unknown));

      Assert.Equal("Turn Heater Off", MugDashboardState.FormatHeaterActionLabel(55));
      Assert.Equal("Resume Heating", MugDashboardState.FormatHeaterActionLabel(0));
   }



   /// <summary>Presets, target ranges, unit conversions, battery, liquid, freshness, and chart summaries format accurately.</summary>
   [Fact]
   public void FormattingHelpers_CoverUnitsBatteryLiquidFreshnessAndChart()
   {
      var preset = new TemperaturePreset { Name = "Coffee", TemperatureCelsius = 55.0 };
      Assert.Equal("Coffee · 131.0°F", MugDashboardState.FormatPresetLabel(preset, EmberTemperatureUnit.Fahrenheit));
      Assert.Contains("55", MugDashboardState.FormatPresetLabel(preset, EmberTemperatureUnit.Celsius), StringComparison.Ordinal);

      Assert.Equal((120.2, 145.4, 1.0), MugDashboardState.GetTargetRange(EmberTemperatureUnit.Fahrenheit));
      Assert.Equal((49.0, 63.0, 0.5), MugDashboardState.GetTargetRange(EmberTemperatureUnit.Celsius));

      Assert.Equal(131.0, MugDashboardState.TargetToDisplayValue(55.0, EmberTemperatureUnit.Fahrenheit));
      Assert.Equal(55.0, MugDashboardState.TargetToDisplayValue(0.0, EmberTemperatureUnit.Celsius));
      Assert.Equal(57.22, MugDashboardState.DisplayValueToTargetCelsius(135.0, EmberTemperatureUnit.Fahrenheit));
      Assert.Equal(144.5, MugDashboardState.TargetToDisplayValue(62.5, EmberTemperatureUnit.Fahrenheit));
      Assert.Equal(62.5, MugDashboardState.DisplayValueToTargetCelsius(144.5, EmberTemperatureUnit.Fahrenheit));
      Assert.Equal(145.4, MugDashboardState.TargetToDisplayValue(63, EmberTemperatureUnit.Fahrenheit));
      Assert.Equal(60.0, MugDashboardState.DisplayValueToTargetCelsius(60.0, EmberTemperatureUnit.Celsius));

      var battery = new EmberBatteryInfo(23, true, 43.0);
      Assert.Equal("23%", MugDashboardState.FormatBatteryCharge(battery));
      Assert.Equal("--", MugDashboardState.FormatBatteryCharge(null));
      Assert.Equal("On Coaster", MugDashboardState.FormatCoasterState(battery));
      Assert.Equal("On Battery", MugDashboardState.FormatCoasterState(new EmberBatteryInfo(80, false, null)));
      Assert.Equal("--", MugDashboardState.FormatCoasterState(null));
      Assert.Contains("Battery temperature:", MugDashboardState.FormatBatteryTemperature(battery, EmberTemperatureUnit.Fahrenheit), StringComparison.Ordinal);
      Assert.Equal("Battery temperature: --", MugDashboardState.FormatBatteryTemperature(null, EmberTemperatureUnit.Fahrenheit));

      Assert.Equal("Empty (0%)", MugDashboardState.FormatLiquidSummary(0, EmberLiquidState.Empty));
      Assert.Equal("100% · At Target", MugDashboardState.FormatLiquidSummary(100, EmberLiquidState.TargetTemperature));
      Assert.Equal("Heating", MugDashboardState.FormatLiquidSummary(null, EmberLiquidState.Heating));

      DateTimeOffset now = new(2026, 12, 13, 15, 0, 0, TimeSpan.Zero);
      Assert.Equal("Not synced yet", MugDashboardState.FormatLastUpdated(null, now));
      Assert.Equal("Updated just now", MugDashboardState.FormatLastUpdated(now.AddSeconds(-2), now));
      Assert.Equal("Updated 20s ago", MugDashboardState.FormatLastUpdated(now.AddSeconds(-20), now));
      Assert.Equal("Updated 3m ago", MugDashboardState.FormatLastUpdated(now.AddMinutes(-3), now));

      Assert.Contains("No session telemetry", MugDashboardState.FormatChartAccessibleSummary([], EmberTemperatureUnit.Fahrenheit), StringComparison.Ordinal);
      IReadOnlyList<MugTelemetrySample> samples =
      [
         new(now.AddMinutes(-2), 54.0, 55.0, 90, EmberLiquidState.Heating),
         new(now, 55.0, 55.0, 88, EmberLiquidState.TargetTemperature),
      ];
      string summary = MugDashboardState.FormatChartAccessibleSummary(samples, EmberTemperatureUnit.Celsius);
      Assert.Contains("2 sample(s)", summary, StringComparison.Ordinal);
      Assert.Contains("Battery 90% → 88%", summary, StringComparison.Ordinal);

      string unavailable = MugDashboardState.FormatChartAccessibleSummary([new(now, null, null, null, EmberLiquidState.Unknown)], EmberTemperatureUnit.Celsius);
      Assert.Contains("Drink temp unavailable", unavailable, StringComparison.Ordinal);
      Assert.Contains("Battery unavailable", unavailable, StringComparison.Ordinal);
   }



   /// <summary>StepTargetCelsius advances by 1°F or 0.5°C per step and clamps to valid mug bounds.</summary>
   [Fact]
   public void StepTargetCelsius_StepsByUnitAndClampsBounds()
   {
      Assert.Equal(55.0, MugDashboardState.StepTargetCelsius(null, 0, EmberTemperatureUnit.Celsius));
      Assert.Equal(55.0, MugDashboardState.StepTargetCelsius(0, 0, EmberTemperatureUnit.Fahrenheit));
      Assert.Equal(58.06, MugDashboardState.StepTargetCelsius(57.5, 1, EmberTemperatureUnit.Fahrenheit));
      Assert.Equal(60.28, MugDashboardState.StepTargetCelsius(57.5, 5, EmberTemperatureUnit.Fahrenheit));
      Assert.Equal(56.94, MugDashboardState.StepTargetCelsius(57.5, -1, EmberTemperatureUnit.Fahrenheit));
      Assert.Equal(58.0, MugDashboardState.StepTargetCelsius(57.5, 1, EmberTemperatureUnit.Celsius));
      Assert.Equal(57.0, MugDashboardState.StepTargetCelsius(57.5, -1, EmberTemperatureUnit.Celsius));
      Assert.Equal(TemperaturePreset.MaxCelsius, MugDashboardState.StepTargetCelsius(63.0, 5, EmberTemperatureUnit.Fahrenheit));
      Assert.Equal(TemperaturePreset.MinCelsius, MugDashboardState.StepTargetCelsius(49.0, -5, EmberTemperatureUnit.Celsius));
   }
}

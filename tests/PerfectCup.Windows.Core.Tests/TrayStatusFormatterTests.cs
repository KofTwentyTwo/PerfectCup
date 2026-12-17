/*
 * Copyright (c) 2026 James Maes
 * SPDX-License-Identifier: MIT
 */

using PerfectCup.Windows.Core.Bluetooth;
using PerfectCup.Windows.Core.Ember;
using PerfectCup.Windows.Core.Mug;


namespace PerfectCup.Windows.Core.Tests;

/// <summary>Tests of <see cref="TrayStatusFormatter"/> across every connection and thermal state.</summary>
public class TrayStatusFormatterTests
{
   /// <summary>Disconnected and transitional states render "--" badge and descriptive tooltips.</summary>
   [Theory]
   [InlineData(ConnectionState.Disconnected, "Disconnected")]
   [InlineData(ConnectionState.Scanning, "Scanning for Ember mugs...")]
   [InlineData(ConnectionState.Connecting, "Connecting to Ember mug...")]
   [InlineData(ConnectionState.Reconnecting, "Reconnecting to Ember mug...")]
   public void NonConnectedStates_RenderDisconnectedBadgeAndTooltip(ConnectionState state, string expectedFragment)
   {
      TrayStatusInfo info = TrayStatusFormatter.Build(state, "Mug", 55.0, 57.0, EmberTemperatureUnit.Fahrenheit, EmberLiquidState.Heating, null);
      Assert.False(info.IsConnected);
      Assert.Equal("--", info.BadgeText);
      Assert.Equal(TrayStatusFormatter.DisconnectedAccentHex, info.AccentHex);
      Assert.Contains(expectedFragment, info.TooltipText, StringComparison.Ordinal);
   }



   /// <summary>Connected heating and at-target states choose expected badges, accents, and tooltips.</summary>
   [Fact]
   public void ConnectedHeatingAndAtTarget_RenderExpectedBadges()
   {
      var chargingBattery = new EmberBatteryInfo(82, true, 31.5);
      TrayStatusInfo heating = TrayStatusFormatter.Build(
         ConnectionState.Connected,
         "Desk Mug",
         55.0,
         57.5,
         EmberTemperatureUnit.Fahrenheit,
         EmberLiquidState.Heating,
         chargingBattery);

      Assert.True(heating.IsConnected);
      Assert.True(heating.IsHeating);
      Assert.False(heating.IsAtTarget);
      Assert.False(heating.IsEmpty);
      Assert.Equal("131", heating.BadgeText);
      Assert.Equal(TrayStatusFormatter.HeatingAccentHex, heating.AccentHex);
      Assert.Contains("Desk Mug", heating.TooltipText, StringComparison.Ordinal);
      Assert.Contains("82% on coaster", heating.TooltipText, StringComparison.Ordinal);
      Assert.Contains("135.5°F", heating.TooltipText, StringComparison.Ordinal);

      TrayStatusInfo atTarget = TrayStatusFormatter.Build(
         ConnectionState.Connected,
         "",
         55.0,
         55.0,
         EmberTemperatureUnit.Celsius,
         EmberLiquidState.TargetTemperature,
         new EmberBatteryInfo(64, false, null));
      Assert.Equal("55", atTarget.BadgeText);
      Assert.Equal(TrayStatusFormatter.AtTargetAccentHex, atTarget.AccentHex);
      Assert.Contains("Ember Mug", atTarget.TooltipText, StringComparison.Ordinal);
   }



   /// <summary>Cooling, empty, heater-off, and overlong mug names format and clamp cleanly.</summary>
   [Fact]
   public void ConnectedCoolingEmptyAndLongName_FormatSafely()
   {
      TrayStatusInfo cooling = TrayStatusFormatter.Build(
         ConnectionState.Connected,
         "Mug",
         61.0,
         55.0,
         EmberTemperatureUnit.Celsius,
         EmberLiquidState.Cooling,
         null);
      Assert.Equal(TrayStatusFormatter.CoolingAccentHex, cooling.AccentHex);

      TrayStatusInfo empty = TrayStatusFormatter.Build(
         ConnectionState.Connected,
         "Mug",
         22.0,
         0.0,
         EmberTemperatureUnit.Celsius,
         EmberLiquidState.Empty,
         null);
      Assert.True(empty.IsEmpty);
      Assert.Equal("--", empty.BadgeText);
      Assert.Equal(TrayStatusFormatter.IdleAccentHex, empty.AccentHex);
      Assert.Contains("Heater Off", empty.TooltipText, StringComparison.Ordinal);

      TrayStatusInfo veryLongName = TrayStatusFormatter.Build(
         ConnectionState.Connected,
         new string('M', 150),
         55.0,
         57.0,
         EmberTemperatureUnit.Fahrenheit,
         EmberLiquidState.Heating,
         new EmberBatteryInfo(82, true, 31.5));
      Assert.Equal(127, veryLongName.TooltipText.Length);
   }
}

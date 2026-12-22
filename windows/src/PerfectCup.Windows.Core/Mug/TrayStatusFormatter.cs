/*
 * Copyright (c) 2026 James Maes
 * SPDX-License-Identifier: MIT
 */

using System.Globalization;
using PerfectCup.Windows.Core.Bluetooth;
using PerfectCup.Windows.Core.Ember;


namespace PerfectCup.Windows.Core.Mug;

/// <summary>Computes the Windows system tray badge text, accent colour, and tooltip from live mug telemetry.</summary>
public static class TrayStatusFormatter
{
   /// <summary>Accent hex when disconnected.</summary>
   public const string DisconnectedAccentHex = "#64748B";

   /// <summary>Accent hex when actively heating.</summary>
   public const string HeatingAccentHex = "#EA580C";

   /// <summary>Accent hex when holding at target temperature.</summary>
   public const string AtTargetAccentHex = "#16A34A";

   /// <summary>Accent hex when cooling toward target.</summary>
   public const string CoolingAccentHex = "#0284C7";

   /// <summary>Accent hex when connected and empty or idle.</summary>
   public const string IdleAccentHex = "#9A3412";



   /// <summary>Builds a <see cref="TrayStatusInfo"/> summarizing the mug's current state for the system tray.</summary>
   public static TrayStatusInfo Build(
      ConnectionState connectionState,
      string mugName,
      double? currentTempCelsius,
      double? targetTempCelsius,
      EmberTemperatureUnit unit,
      EmberLiquidState liquidState,
      EmberBatteryInfo? battery)
   {
      if(connectionState != ConnectionState.Connected)
      {
         string statusLabel = connectionState switch
         {
            ConnectionState.Scanning => "Scanning for Ember mugs...",
            ConnectionState.Connecting => "Connecting to Ember mug...",
            ConnectionState.Reconnecting => "Reconnecting to Ember mug...",
            _ => "Disconnected",
         };

         return new TrayStatusInfo(
            IsConnected: false,
            BadgeText: "--",
            TooltipText: $"PerfectCup - {statusLabel}",
            AccentHex: DisconnectedAccentHex,
            IsHeating: false,
            IsAtTarget: false,
            IsEmpty: true);
      }

      bool isEmpty = liquidState == EmberLiquidState.Empty;
      bool isHeating = liquidState == EmberLiquidState.Heating;
      bool isAtTarget = liquidState == EmberLiquidState.TargetTemperature;

      string badgeText = BuildBadgeText(currentTempCelsius, unit, isEmpty);
      string accentHex = ResolveAccentHex(liquidState);
      string tooltipText = BuildTooltipText(mugName, currentTempCelsius, targetTempCelsius, unit, liquidState, battery);

      return new TrayStatusInfo(
         IsConnected: true,
         BadgeText: badgeText,
         TooltipText: tooltipText,
         AccentHex: accentHex,
         IsHeating: isHeating,
         IsAtTarget: isAtTarget,
         IsEmpty: isEmpty);
   }



   /// <summary>Formats the compact 2-3 character temperature or state badge drawn inside the tray icon.</summary>
   private static string BuildBadgeText(double? currentTempCelsius, EmberTemperatureUnit unit, bool isEmpty)
   {
      if(isEmpty || currentTempCelsius is null)
      {
         return "--";
      }

      double display = unit == EmberTemperatureUnit.Fahrenheit
         ? EmberProtocolCodec.CelsiusToFahrenheit(currentTempCelsius.Value)
         : currentTempCelsius.Value;
      int rounded = (int)Math.Round(display, MidpointRounding.AwayFromZero);
      return string.Create(CultureInfo.InvariantCulture, $"{rounded}");
   }



   /// <summary>Selects a high-contrast tray badge colour matching the mug's thermal state.</summary>
   private static string ResolveAccentHex(EmberLiquidState liquidState) => liquidState switch
   {
      EmberLiquidState.Heating => HeatingAccentHex,
      EmberLiquidState.TargetTemperature => AtTargetAccentHex,
      EmberLiquidState.Cooling => CoolingAccentHex,
      _ => IdleAccentHex,
   };



   /// <summary>Constructs the hover tooltip text (kept within Windows NotifyIcon's 127-character limit).</summary>
   private static string BuildTooltipText(
      string mugName,
      double? currentTempCelsius,
      double? targetTempCelsius,
      EmberTemperatureUnit unit,
      EmberLiquidState liquidState,
      EmberBatteryInfo? battery)
   {
      string label = string.IsNullOrWhiteSpace(mugName) ? "Ember Mug" : mugName;
      string tempPart = (currentTempCelsius, liquidState) switch
      {
         ({ } current, EmberLiquidState.Standby) => $"{EmberProtocolCodec.FormatTemperature(current, unit)} ({EmberProtocolCodec.FormatLiquidState(liquidState)})",
         ({ } current, not EmberLiquidState.Empty) => EmberProtocolCodec.FormatTemperature(current, unit),
         _ => EmberProtocolCodec.FormatLiquidState(liquidState),
      };
      string targetPart = targetTempCelsius is > 0
         ? $" -> {EmberProtocolCodec.FormatTemperature(targetTempCelsius.Value, unit)}"
         : " (Heater Off)";
      string batteryPart = battery is { } info
         ? string.Create(CultureInfo.InvariantCulture, $" | {info.Percent}%{(info.OnChargingBase ? " on coaster" : " on battery")}")
         : "";
      string full = $"PerfectCup - {label}: {tempPart}{targetPart}{batteryPart}";
      return full.Length <= 127 ? full : full[..127];
   }
}

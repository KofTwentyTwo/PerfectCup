/*
 * Copyright (c) 2026 James Maes
 * SPDX-License-Identifier: MIT
 */

namespace PerfectCup.Windows.Core.Mug;

/// <summary>Complete point-in-time snapshot of mug state and GATT characteristics for JSON export.</summary>
public sealed class EmberDebugSnapshot
{
   /// <summary>UTC timestamp when the snapshot was generated.</summary>
   public DateTimeOffset CapturedUtc { get; set; }

   /// <summary>Current connection lifecycle state.</summary>
   public string ConnectionState { get; set; } = "";

   /// <summary>Whether the simulated demo transport is active.</summary>
   public bool IsSimulated { get; set; }

   /// <summary>Bluetooth address in colon-separated hex.</summary>
   public string BluetoothAddress { get; set; } = "";

   /// <summary>Configured mug name.</summary>
   public string MugName { get; set; } = "";

   /// <summary>Detected hardware model name.</summary>
   public string ModelName { get; set; } = "";

   /// <summary>Detected hardware model code.</summary>
   public string ModelCode { get; set; } = "";

   /// <summary>Detected enclosure finish.</summary>
   public string DeviceColour { get; set; } = "";

   /// <summary>Nominal liquid capacity in milliliters.</summary>
   public int? CapacityMl { get; set; }

   /// <summary>Factory serial number, if read.</summary>
   public string SerialNumber { get; set; } = "";

   /// <summary>Base64 mug identifier, if read.</summary>
   public string MugId { get; set; } = "";

   /// <summary>Last observed signal strength in dBm.</summary>
   public short? Rssi { get; set; }

   /// <summary>Current drink temperature in Celsius.</summary>
   public double? CurrentTempCelsius { get; set; }

   /// <summary>Target drink temperature in Celsius (0 means heater off).</summary>
   public double? TargetTempCelsius { get; set; }

   /// <summary>Formatted current temperature in the active display unit.</summary>
   public string CurrentTempDisplay { get; set; } = "";

   /// <summary>Formatted target temperature in the active display unit.</summary>
   public string TargetTempDisplay { get; set; } = "";

   /// <summary>Active display unit.</summary>
   public string TemperatureUnit { get; set; } = "";

   /// <summary>Current liquid state name.</summary>
   public string LiquidState { get; set; } = "";

   /// <summary>Raw liquid level reading.</summary>
   public int? LiquidLevelRaw { get; set; }

   /// <summary>Scaled liquid level percentage.</summary>
   public int? LiquidLevelPercent { get; set; }

   /// <summary>Battery percentage (0..100).</summary>
   public int? BatteryPercent { get; set; }

   /// <summary>Whether the mug is currently on its charging coaster.</summary>
   public bool? OnChargingBase { get; set; }

   /// <summary>Battery temperature in Celsius, if reported.</summary>
   public double? BatteryTempCelsius { get; set; }

   /// <summary>Raw battery voltage byte, if reported.</summary>
   public int? BatteryVoltage { get; set; }

   /// <summary>Hardware battery state-of-health status (always honestly reported).</summary>
   public string BatteryHealthStatus { get; set; } = BatteryEnduranceTracker.HardwareHealthNotReported;

   /// <summary>Observed heating endurance summary relative to the user's personal baseline.</summary>
   public BatteryEnduranceSummary? BatteryEndurance { get; set; }

   /// <summary>LED RGBA colour in #RRGGBBAA format.</summary>
   public string LedColorHex { get; set; } = "";

   /// <summary>Firmware version string.</summary>
   public string FirmwareSummary { get; set; } = "";

   /// <summary>Mug clock and timezone string.</summary>
   public string MugClock { get; set; } = "";

   /// <summary>Whether the mug reports a non-zero UDSK (writable state).</summary>
   public bool CanWrite { get; set; }

   /// <summary>Presence summary for DSK (redacted for safe sharing).</summary>
   public string DskStatus { get; set; } = "";

   /// <summary>Presence summary for UDSK (redacted for safe sharing).</summary>
   public string UdskStatus { get; set; } = "";

   /// <summary>All raw GATT characteristic reads from the latest refresh.</summary>
   public IList<EmberGattDebugEntry> Characteristics { get; set; } = [];
}

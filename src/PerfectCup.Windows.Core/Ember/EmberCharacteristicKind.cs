/*
 * Copyright (c) 2026 James Maes
 * SPDX-License-Identifier: MIT
 */

namespace PerfectCup.Windows.Core.Ember;

/// <summary>Known Ember Mug GATT characteristic identifiers (the 16-bit prefix of <see cref="EmberUuids"/>).</summary>
public enum EmberCharacteristicKind
{
   /// <summary>Mug name as UTF-8 bytes (0x0001, read/write).</summary>
   MugName = 1,

   /// <summary>Current drink temperature in hundredths of a degree Celsius (0x0002, read).</summary>
   CurrentTemperature = 2,

   /// <summary>Target drink temperature in hundredths of a degree Celsius (0x0003, read/write).</summary>
   TargetTemperature = 3,

   /// <summary>Temperature display unit: 0 = Celsius, 1 = Fahrenheit (0x0004, read/write).</summary>
   TemperatureUnit = 4,

   /// <summary>Liquid level sensor reading (0x0005, read).</summary>
   LiquidLevel = 5,

   /// <summary>Unix timestamp and timezone hour offset (0x0006, read/write).</summary>
   DateTimeAndZone = 6,

   /// <summary>Battery percentage, charging state, and optional battery temperature (0x0007, read).</summary>
   Battery = 7,

   /// <summary>Liquid state code (0x0008, read).</summary>
   LiquidState = 8,

   /// <summary>Travel mug volume level (0x0009, read/write).</summary>
   Volume = 9,

   /// <summary>Last location coordinates (0x000A, write).</summary>
   LastLocation = 10,

   /// <summary>Acceleration / motion sensor value (0x000B, read).</summary>
   Acceleration = 11,

   /// <summary>Firmware, hardware, and bootloader version numbers (0x000C, read).</summary>
   Firmware = 12,

   /// <summary>Mug unique ID and serial number (0x000D, read).</summary>
   MugId = 13,

   /// <summary>Device Security Key (0x000E, read).</summary>
   Dsk = 14,

   /// <summary>User Device Security Key used to authorize writes (0x000F, read/write).</summary>
   Udsk = 15,

   /// <summary>Control register address selector (0x0010, read/write).</summary>
   ControlRegisterAddress = 16,

   /// <summary>Control register data / battery voltage info (0x0011, read/write).</summary>
   ControlRegisterData = 17,

   /// <summary>Push event notification stream (0x0012, notify/read).</summary>
   PushEvent = 18,

   /// <summary>Drink statistics stream (0x0013, notify).</summary>
   Statistics = 19,

   /// <summary>Mug LED RGBA color bytes (0x0014, read/write).</summary>
   LedColor = 20,
}

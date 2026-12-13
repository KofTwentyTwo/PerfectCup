/*
 * Copyright (c) 2026 James Maes
 * SPDX-License-Identifier: MIT
 */

namespace PerfectCup.Windows.Core.Ember;

/// <summary>Event codes pushed by the mug over characteristic 0x0012.</summary>
public enum EmberPushEventKind
{
   /// <summary>Battery percentage changed (1).</summary>
   BatteryChanged = 1,

   /// <summary>Mug was placed on its charging coaster (2).</summary>
   ChargerConnected = 2,

   /// <summary>Mug was lifted off its charging coaster (3).</summary>
   ChargerDisconnected = 3,

   /// <summary>Target temperature changed (4).</summary>
   TargetTemperatureChanged = 4,

   /// <summary>Current drink temperature changed (5).</summary>
   DrinkTemperatureChanged = 5,

   /// <summary>Authentication info (UDSK) is missing (6).</summary>
   AuthInfoNotFound = 6,

   /// <summary>Liquid level changed (7).</summary>
   LiquidLevelChanged = 7,

   /// <summary>Liquid state changed (8).</summary>
   LiquidStateChanged = 8,

   /// <summary>Battery voltage state changed (9).</summary>
   BatteryVoltageStateChanged = 9,

   /// <summary>Unrecognized push event byte.</summary>
   Unknown = 255,
}

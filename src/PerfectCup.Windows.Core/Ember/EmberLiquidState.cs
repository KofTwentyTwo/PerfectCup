/*
 * Copyright (c) 2026 James Maes
 * SPDX-License-Identifier: MIT
 */

namespace PerfectCup.Windows.Core.Ember;

/// <summary>Thermal and fill state reported by characteristic 0x0008.</summary>
public enum EmberLiquidState
{
   /// <summary>Mug is in standby / asleep.</summary>
   Standby = 0,

   /// <summary>Mug is empty.</summary>
   Empty = 1,

   /// <summary>Liquid is being poured into the mug.</summary>
   Filling = 2,

   /// <summary>Cold liquid detected with temperature control inactive.</summary>
   ColdNoTempControl = 3,

   /// <summary>Liquid is warmer than the target and cooling down.</summary>
   Cooling = 4,

   /// <summary>Heater is actively warming the liquid toward the target.</summary>
   Heating = 5,

   /// <summary>Liquid is holding at the target temperature.</summary>
   TargetTemperature = 6,

   /// <summary>Warm liquid detected with temperature control inactive (heater off).</summary>
   WarmNoTempControl = 7,

   /// <summary>State not yet read or unrecognized byte value.</summary>
   Unknown = 255,
}

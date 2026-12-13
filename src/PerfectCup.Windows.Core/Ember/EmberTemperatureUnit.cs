/*
 * Copyright (c) 2026 James Maes
 * SPDX-License-Identifier: MIT
 */

namespace PerfectCup.Windows.Core.Ember;

/// <summary>Temperature display unit stored on the mug (characteristic 0x0004).</summary>
public enum EmberTemperatureUnit
{
   /// <summary>Degrees Celsius (byte value 0).</summary>
   Celsius = 0,

   /// <summary>Degrees Fahrenheit (byte value 1).</summary>
   Fahrenheit = 1,
}

/*
 * Copyright (c) 2026 James Maes
 * SPDX-License-Identifier: MIT
 */

namespace PerfectCup.Windows.Core;

/// <summary>A named target-temperature preset stored in <see cref="AppSettings"/>.</summary>
public sealed class TemperaturePreset
{
   /// <summary>Minimum allowed target temperature in degrees Celsius.</summary>
   public const double MinCelsius = 49.0;

   /// <summary>Maximum allowed target temperature in degrees Celsius.</summary>
   public const double MaxCelsius = 63.0;

   /// <summary>Default target temperature in degrees Celsius (Coffee, 131 °F).</summary>
   public const double DefaultCelsius = 55.0;



   /// <summary>Display label for the preset (for example, "Coffee").</summary>
   public string Name { get; set; } = "Coffee";

   /// <summary>Target temperature in degrees Celsius.</summary>
   public double TemperatureCelsius { get; set; } = 55.0;



   /// <summary>Repairs missing labels and clamps the temperature into the safe Ember range.</summary>
   public void Sanitize()
   {
      Name = string.IsNullOrWhiteSpace(Name) ? "Preset" : Name.Trim();
      TemperatureCelsius = Math.Clamp(Math.Round(TemperatureCelsius, 1), MinCelsius, MaxCelsius);
   }
}

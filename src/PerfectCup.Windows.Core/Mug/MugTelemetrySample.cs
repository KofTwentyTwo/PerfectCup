/*
 * Copyright (c) 2026 James Maes
 * SPDX-License-Identifier: MIT
 */

using PerfectCup.Windows.Core.Ember;


namespace PerfectCup.Windows.Core.Mug;

/// <summary>One timestamped telemetry point plotted in the Debugging Window's live history chart.</summary>
public sealed record MugTelemetrySample(
   DateTimeOffset TimestampUtc,
   double? CurrentTempCelsius,
   double? TargetTempCelsius,
   int? BatteryPercent,
   EmberLiquidState LiquidState);

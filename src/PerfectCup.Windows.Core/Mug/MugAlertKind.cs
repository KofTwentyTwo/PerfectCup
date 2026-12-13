/*
 * Copyright (c) 2026 James Maes
 * SPDX-License-Identifier: MIT
 */

namespace PerfectCup.Windows.Core.Mug;

/// <summary>Proactive desktop notification categories emitted by <see cref="MugAlertEvaluator"/>.</summary>
public enum MugAlertKind
{
   /// <summary>The drink reached the configured target temperature.</summary>
   TargetTemperatureReached,

   /// <summary>The mug battery dropped to or below the configured low-battery threshold while off the coaster.</summary>
   LowBattery,
}

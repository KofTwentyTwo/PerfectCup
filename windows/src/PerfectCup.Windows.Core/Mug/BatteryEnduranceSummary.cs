/*
 * Copyright (c) 2026 James Maes
 * SPDX-License-Identifier: MIT
 */

namespace PerfectCup.Windows.Core.Mug;

/// <summary>
/// Honest, baseline-relative heating endurance summary for one Ember mug.
/// Always separates hardware battery health (not reported by the mug) from observed heating runtime.
/// </summary>
public sealed record BatteryEnduranceSummary(
   string MugKey,
   string HardwareHealthStatus,
   int TotalTrials,
   int CalibratedTrials,
   int PassiveTrials,
   double? BaselineMinutes,
   double? LatestMinutes,
   double? MinMinutes,
   double? MaxMinutes,
   int? EnduranceIndexPercent,
   string HeadlineDisplay,
   string DetailDisplay);

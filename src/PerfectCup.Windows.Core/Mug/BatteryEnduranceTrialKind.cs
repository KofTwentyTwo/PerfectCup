/*
 * Copyright (c) 2026 James Maes
 * SPDX-License-Identifier: MIT
 */

namespace PerfectCup.Windows.Core.Mug;

/// <summary>Whether a recorded heating-endurance trial came from passive daily use or a guided calibration test.</summary>
public enum BatteryEnduranceTrialKind
{
   /// <summary>Automatically observed uninterrupted off-coaster heating session.</summary>
   PassiveObserved = 0,

   /// <summary>User-initiated standardized full-charge-to-cutoff calibration run.</summary>
   GuidedCalibration = 1,
}

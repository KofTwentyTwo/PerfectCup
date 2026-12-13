/*
 * Copyright (c) 2026 James Maes
 * SPDX-License-Identifier: MIT
 */

namespace PerfectCup.Windows.Core.Mug;

/// <summary>Lifecycle state of a user-initiated guided battery endurance calibration test.</summary>
public enum GuidedCalibrationState
{
   /// <summary>No guided calibration test is active.</summary>
   Idle = 0,

   /// <summary>Waiting for the mug to be charged, filled, off the coaster, and heating at the calibration target.</summary>
   WaitingForPrep = 1,

   /// <summary>Actively timing an uninterrupted off-coaster heating run until the battery cutoff threshold.</summary>
   Running = 2,

   /// <summary>The guided calibration test completed and recorded a verified trial.</summary>
   Completed = 3,

   /// <summary>The user cancelled the guided calibration test before completion.</summary>
   Cancelled = 4,

   /// <summary>The run was invalidated by docking, emptying, refilling, turning the heater off, or a telemetry gap.</summary>
   Invalidated = 5,
}

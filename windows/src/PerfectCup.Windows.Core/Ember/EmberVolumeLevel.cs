/*
 * Copyright (c) 2026 James Maes
 * SPDX-License-Identifier: MIT
 */

namespace PerfectCup.Windows.Core.Ember;

/// <summary>Audio alert volume level on Ember Travel Mugs (characteristic 0x0009).</summary>
public enum EmberVolumeLevel
{
   /// <summary>Low volume (0).</summary>
   Low = 0,

   /// <summary>Medium volume (1).</summary>
   Medium = 1,

   /// <summary>High volume (2).</summary>
   High = 2,
}

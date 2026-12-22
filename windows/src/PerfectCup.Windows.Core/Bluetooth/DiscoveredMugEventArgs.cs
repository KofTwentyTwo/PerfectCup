/*
 * Copyright (c) 2026 James Maes
 * SPDX-License-Identifier: MIT
 */

namespace PerfectCup.Windows.Core.Bluetooth;

/// <summary>Event arguments carrying a newly discovered or updated <see cref="DiscoveredMug"/>.</summary>
public sealed class DiscoveredMugEventArgs(DiscoveredMug mug) : EventArgs
{
   /// <summary>The discovered Ember device.</summary>
   public DiscoveredMug Mug { get; } = mug;
}

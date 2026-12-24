/*
 * Copyright (c) 2026 James Maes
 * SPDX-License-Identifier: MIT
 */

namespace PerfectCup.Windows.Core.Mug;

/// <summary>An Ember mug that can be selected from the tray switcher or context menu.</summary>
public sealed record MugSwitchOption(
   ulong BluetoothAddress,
   string Name,
   string Detail,
   bool IsActive,
   bool IsConnected,
   bool IsSimulated);

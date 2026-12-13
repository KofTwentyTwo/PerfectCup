/*
 * Copyright (c) 2026 James Maes
 * SPDX-License-Identifier: MIT
 */

namespace PerfectCup.Windows.Core.Bluetooth;

/// <summary>Event arguments raised when the OS or transport stops an active BLE advertisement scan.</summary>
public sealed class ScanStoppedEventArgs(string reason, bool isError) : EventArgs
{
   /// <summary>Human-readable explanation for why scanning stopped.</summary>
   public string Reason { get; } = reason;

   /// <summary>Whether scanning stopped due to a Bluetooth radio or permission error.</summary>
   public bool IsError { get; } = isError;
}

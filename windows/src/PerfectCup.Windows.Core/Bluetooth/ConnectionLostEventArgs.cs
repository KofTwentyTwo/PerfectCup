/*
 * Copyright (c) 2026 James Maes
 * SPDX-License-Identifier: MIT
 */

namespace PerfectCup.Windows.Core.Bluetooth;

/// <summary>Event arguments describing an unexpected Bluetooth link disconnection.</summary>
public sealed class ConnectionLostEventArgs(string reason) : EventArgs
{
   /// <summary>Diagnostic reason reported by the Bluetooth transport.</summary>
   public string Reason { get; } = reason;
}

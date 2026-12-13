/*
 * Copyright (c) 2026 James Maes
 * SPDX-License-Identifier: MIT
 */

namespace PerfectCup.Windows.Core.Bluetooth;

/// <summary>Lifecycle state of the Bluetooth connection to an Ember mug.</summary>
public enum ConnectionState
{
   /// <summary>No mug is connected and no connection attempt is active.</summary>
   Disconnected,

   /// <summary>Scanning for nearby Ember Bluetooth LE advertisements.</summary>
   Scanning,

   /// <summary>Opening a GATT session with a chosen mug.</summary>
   Connecting,

   /// <summary>Connected to a mug with GATT telemetry available.</summary>
   Connected,

   /// <summary>Lost connection to a previously connected mug and trying to re-establish it.</summary>
   Reconnecting,
}

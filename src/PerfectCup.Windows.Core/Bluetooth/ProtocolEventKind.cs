/*
 * Copyright (c) 2026 James Maes
 * SPDX-License-Identifier: MIT
 */

namespace PerfectCup.Windows.Core.Bluetooth;

/// <summary>Category of an entry in the live protocol debugging stream.</summary>
public enum ProtocolEventKind
{
   /// <summary>BLE advertisement or paired-device discovery.</summary>
   Discovery,

   /// <summary>Connect, disconnect, pairing, or reconnect transition.</summary>
   Connection,

   /// <summary>Notification received on the Push Event characteristic (0x0012).</summary>
   PushEvent,

   /// <summary>Notification received on the Statistics characteristic (0x0013).</summary>
   Statistics,

   /// <summary>GATT characteristic read.</summary>
   GattRead,

   /// <summary>GATT characteristic write.</summary>
   GattWrite,

   /// <summary>Protocol or transport error.</summary>
   Error,
}

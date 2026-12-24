/*
 * Copyright (c) 2026 James Maes
 * SPDX-License-Identifier: MIT
 */

namespace PerfectCup.Windows.Tray;

/// <summary>Event payload identifying the Bluetooth address selected from the tray Switch Device submenu.</summary>
public sealed class DeviceSwitchRequestedEventArgs(ulong bluetoothAddress) : EventArgs
{
   /// <summary>Bluetooth address of the mug chosen from the tray context menu.</summary>
   public ulong BluetoothAddress { get; } = bluetoothAddress;
}

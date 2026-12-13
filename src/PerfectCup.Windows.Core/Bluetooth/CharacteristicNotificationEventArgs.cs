/*
 * Copyright (c) 2026 James Maes
 * SPDX-License-Identifier: MIT
 */

namespace PerfectCup.Windows.Core.Bluetooth;

/// <summary>Event arguments carrying a GATT characteristic notification payload.</summary>
public sealed class CharacteristicNotificationEventArgs(EmberCharacteristicNotification notification) : EventArgs
{
   /// <summary>The incoming GATT notification.</summary>
   public EmberCharacteristicNotification Notification { get; } = notification;
}

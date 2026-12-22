/*
 * Copyright (c) 2026 James Maes
 * SPDX-License-Identifier: MIT
 */

namespace PerfectCup.Windows.Core.Bluetooth;

/// <summary>Raw payload delivered by a subscribed GATT characteristic notification.</summary>
public sealed record EmberCharacteristicNotification(
   Guid CharacteristicUuid,
   byte[] Payload,
   DateTimeOffset TimestampUtc);

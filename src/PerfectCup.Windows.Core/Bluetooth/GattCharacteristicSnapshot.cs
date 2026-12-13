/*
 * Copyright (c) 2026 James Maes
 * SPDX-License-Identifier: MIT
 */

namespace PerfectCup.Windows.Core.Bluetooth;

/// <summary>One raw GATT characteristic observation shown in the debugging window.</summary>
public sealed record GattCharacteristicSnapshot(
   Guid ServiceUuid,
   Guid CharacteristicUuid,
   string Name,
   string Properties,
   byte[] RawBytes,
   string HexValue,
   string DecodedValue,
   string? ReadError,
   DateTimeOffset UpdatedUtc);

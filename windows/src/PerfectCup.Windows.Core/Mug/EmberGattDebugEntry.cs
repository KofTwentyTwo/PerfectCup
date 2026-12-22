/*
 * Copyright (c) 2026 James Maes
 * SPDX-License-Identifier: MIT
 */

namespace PerfectCup.Windows.Core.Mug;

/// <summary>Serializable representation of one raw GATT characteristic for debug export.</summary>
public sealed class EmberGattDebugEntry
{
   /// <summary>Parent GATT service UUID.</summary>
   public string ServiceUuid { get; set; } = "";

   /// <summary>Characteristic UUID.</summary>
   public string CharacteristicUuid { get; set; } = "";

   /// <summary>Human-readable characteristic name.</summary>
   public string Name { get; set; } = "";

   /// <summary>GATT properties (Read, Write, Notify).</summary>
   public string Properties { get; set; } = "";

   /// <summary>Raw payload encoded as uppercase hex bytes.</summary>
   public string HexValue { get; set; } = "";

   /// <summary>Decoded human-readable value.</summary>
   public string DecodedValue { get; set; } = "";

   /// <summary>Read error message, if reading failed.</summary>
   public string? ReadError { get; set; }

   /// <summary>UTC timestamp of the last read.</summary>
   public DateTimeOffset UpdatedUtc { get; set; }
}

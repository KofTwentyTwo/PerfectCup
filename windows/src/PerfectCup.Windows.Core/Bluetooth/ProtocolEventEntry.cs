/*
 * Copyright (c) 2026 James Maes
 * SPDX-License-Identifier: MIT
 */

using System.Globalization;


namespace PerfectCup.Windows.Core.Bluetooth;

/// <summary>One timestamped protocol trace entry shown in the debugging window.</summary>
public sealed record ProtocolEventEntry(
   DateTimeOffset TimestampUtc,
   ProtocolEventKind Kind,
   string Summary,
   string RawHex)
{
   /// <summary>Compact UTC time string for tabular display.</summary>
   public string TimestampText => TimestampUtc.ToString("HH:mm:ss.fff", CultureInfo.InvariantCulture);
}

/*
 * Copyright (c) 2026 James Maes
 * SPDX-License-Identifier: MIT
 */

using PerfectCup.Windows.Core.Ember;


namespace PerfectCup.Windows.Core.Bluetooth;

/// <summary>An Ember Bluetooth device discovered via BLE scan or Windows paired-device enumeration.</summary>
public sealed record DiscoveredMug(
   ulong BluetoothAddress,
   string LocalName,
   short Rssi,
   bool IsPaired,
   EmberModelInfo ModelInfo,
   IReadOnlyList<Guid> ServiceUuids,
   ushort? ManufacturerCompanyId,
   string ManufacturerDataHex,
   DateTimeOffset LastSeenUtc)
{
   /// <summary>Formatted Bluetooth MAC address (XX:XX:XX:XX:XX:XX).</summary>
   public string AddressText => EmberProtocolCodec.FormatBluetoothAddress(BluetoothAddress);



   /// <summary>Human-friendly label combining advertised name, model, and address.</summary>
   public string DisplayLabel => string.IsNullOrWhiteSpace(LocalName)
      ? $"{ModelInfo.DisplayName} ({AddressText})"
      : $"{LocalName} ({AddressText})";
}

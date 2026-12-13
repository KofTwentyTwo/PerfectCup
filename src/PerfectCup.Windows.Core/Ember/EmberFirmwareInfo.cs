/*
 * Copyright (c) 2026 James Maes
 * SPDX-License-Identifier: MIT
 */

using System.Buffers.Binary;
using System.Runtime.InteropServices;


namespace PerfectCup.Windows.Core.Ember;

/// <summary>Firmware, hardware, and bootloader version integers reported by characteristic 0x000C.</summary>
[StructLayout(LayoutKind.Auto)]
public readonly record struct EmberFirmwareInfo(int FirmwareVersion, int HardwareVersion, int BootloaderVersion)
{
   /// <summary>Decodes the 6-byte little-endian firmware payload, returning null if truncated.</summary>
   public static EmberFirmwareInfo? TryFromBytes(ReadOnlySpan<byte> data)
   {
      if(data.Length < 6)
      {
         return null;
      }

      int firmwareVersion = BinaryPrimitives.ReadUInt16LittleEndian(data[0..2]);
      int hardwareVersion = BinaryPrimitives.ReadUInt16LittleEndian(data[2..4]);
      int bootloaderVersion = BinaryPrimitives.ReadUInt16LittleEndian(data[4..6]);
      return new EmberFirmwareInfo(firmwareVersion, hardwareVersion, bootloaderVersion);
   }
}

/*
 * Copyright (c) 2026 James Maes
 * SPDX-License-Identifier: MIT
 */

using System.Buffers.Binary;


namespace PerfectCup.Windows.Core.Ember;

/// <summary>Battery percentage, charging coaster state, and optional battery temperature (characteristic 0x0007).</summary>
public readonly record struct EmberBatteryInfo(int Percent, bool OnChargingBase, double? TemperatureCelsius)
{
   /// <summary>Decodes raw battery bytes from the mug, returning null when fewer than 2 bytes are present.</summary>
   public static EmberBatteryInfo? TryFromBytes(ReadOnlySpan<byte> data)
   {
      if(data.Length < 2)
      {
         return null;
      }

      int percent = Math.Clamp(data[0], (byte)0, (byte)100);
      bool onChargingBase = data[1] == 1;
      double? temperatureCelsius = null;
      if(data.Length >= 4)
      {
         ushort raw = BinaryPrimitives.ReadUInt16LittleEndian(data[2..4]);
         if(raw is > 0 and < 10000)
         {
            temperatureCelsius = Math.Round(raw * 0.01, 2);
         }
      }

      return new EmberBatteryInfo(percent, onChargingBase, temperatureCelsius);
   }
}

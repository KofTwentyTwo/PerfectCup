/*
 * Copyright (c) 2026 James Maes
 * SPDX-License-Identifier: MIT
 */

using System.Text;


namespace PerfectCup.Windows.Core.Ember;

/// <summary>Mug identifier and factory serial number decoded from characteristic 0x000D.</summary>
public readonly record struct EmberMugMeta(string MugId, string SerialNumber)
{
   /// <summary>
   /// Decodes the raw Mug ID characteristic: 6-byte base64 ID followed by an optional separator byte
   /// (Mug 2 uses a dash, Mug 3 omits it) and the ASCII serial number.
   /// </summary>
   public static EmberMugMeta? TryFromBytes(ReadOnlySpan<byte> data)
   {
      if(data.Length < 7)
      {
         return null;
      }

      string mugId = Convert.ToBase64String(data[0..6]);
      byte seventh = data[6];
      bool isAlphanumeric = (seventh is >= (byte)'0' and <= (byte)'9')
         || (seventh is >= (byte)'A' and <= (byte)'Z')
         || (seventh is >= (byte)'a' and <= (byte)'z');
      int serialStart = isAlphanumeric ? 6 : 7;
      string serial = serialStart < data.Length
         ? Encoding.UTF8.GetString(data[serialStart..]).TrimEnd('\0')
         : "";
      return new EmberMugMeta(mugId, serial);
   }
}

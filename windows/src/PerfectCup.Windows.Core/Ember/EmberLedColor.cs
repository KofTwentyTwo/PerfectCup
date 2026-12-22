/*
 * Copyright (c) 2026 James Maes
 * SPDX-License-Identifier: MIT
 */

using System.Globalization;
using System.Runtime.InteropServices;


namespace PerfectCup.Windows.Core.Ember;

/// <summary>Four-byte RGBA colour reported by and written to the mug's LED characteristic (0x0014).</summary>
[StructLayout(LayoutKind.Auto)]
public readonly record struct EmberLedColor(byte Red, byte Green, byte Blue, byte Alpha = 255)
{
   /// <summary>Default white LED colour at full brightness.</summary>
   public static EmberLedColor White { get; } = new(255, 255, 255, 255);



   /// <summary>Formats the RGB channels as an uppercase #RRGGBB hex string.</summary>
   public string ToHex() => string.Create(CultureInfo.InvariantCulture, $"#{Red:X2}{Green:X2}{Blue:X2}");



   /// <summary>Formats the RGBA channels as an uppercase #RRGGBBAA hex string.</summary>
   public string ToRgbaHex() => string.Create(CultureInfo.InvariantCulture, $"#{Red:X2}{Green:X2}{Blue:X2}{Alpha:X2}");



   /// <summary>Encodes this colour into the four-byte RGBA payload the mug expects.</summary>
   public byte[] ToBytes() => [Red, Green, Blue, Alpha];



   /// <summary>Decodes a 4-byte RGBA payload from the mug, returning null if fewer than 4 bytes are present.</summary>
   public static EmberLedColor? TryFromBytes(ReadOnlySpan<byte> data)
   {
      if(data.Length < 4)
      {
         return null;
      }

      return new EmberLedColor(data[0], data[1], data[2], data[3]);
   }



   /// <summary>Parses a #RRGGBB or #RRGGBBAA hex string into an <see cref="EmberLedColor"/>.</summary>
   public static bool TryParseHex(string? text, out EmberLedColor color)
   {
      color = default;
      if(string.IsNullOrWhiteSpace(text))
      {
         return false;
      }

      ReadOnlySpan<char> trimmed = text.AsSpan().Trim();
      if(trimmed.Length > 0 && trimmed[0] == '#')
      {
         trimmed = trimmed[1..];
      }

      if(trimmed.Length != 6 && trimmed.Length != 8)
      {
         return false;
      }

      if(!byte.TryParse(trimmed[0..2], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte red)
         || !byte.TryParse(trimmed[2..4], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte green)
         || !byte.TryParse(trimmed[4..6], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out byte blue))
      {
         return false;
      }

      byte alpha = 255;
      if(trimmed.Length == 8 && !byte.TryParse(trimmed[6..8], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out alpha))
      {
         return false;
      }

      color = new EmberLedColor(red, green, blue, alpha);
      return true;
   }
}

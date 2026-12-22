/*
 * Copyright (c) 2026 James Maes
 * SPDX-License-Identifier: MIT
 */

using PerfectCup.Windows.Core.Ember;


namespace PerfectCup.Windows.Core.Tests;

/// <summary>
/// Deterministic seeded fuzz/property tests over <see cref="EmberProtocolCodec"/> and BLE payload structs
/// (K22-TEST-23 / K22-TEST-25). Verifies that arbitrary untrusted Bluetooth payloads never throw and never
/// violate safety invariants (clamped battery percentages, valid hex/names, bounded timezone offsets).
/// </summary>
[Trait("Category", "Fuzz")]
public class EmberProtocolFuzzTests
{
   /// <summary>Fuzzes every BLE binary decoder across 2,000 deterministic mutated payloads of length 0..64.</summary>
   [Fact]
   public void AllBinaryDecoders_SurviveUntrustedArbitraryPayloads()
   {
      var rng = new Random(20261212);
      Guid[] allCharacteristicUuids = Enum.GetValues<EmberCharacteristicKind>()
         .Select(EmberUuids.ForCharacteristic)
         .ToArray();

      for(int iteration = 0; iteration < 2000; iteration++)
      {
         int length = iteration < 65 ? iteration : rng.Next(0, 65);
         byte[] payload = new byte[length];
         rng.NextBytes(payload);

         double? temp = EmberProtocolCodec.DecodeTemperatureCelsius(payload);
         if(temp is not null)
         {
            Assert.InRange(temp.Value, 0.0, 655.35);
         }

         EmberBatteryInfo? battery = EmberBatteryInfo.TryFromBytes(payload);
         if(battery is not null)
         {
            Assert.InRange(battery.Value.Percent, 0, 100);
            if(battery.Value.TemperatureCelsius is { } batteryTemp)
            {
               Assert.InRange(batteryTemp, 0.01, 99.99);
            }
         }

         _ = EmberFirmwareInfo.TryFromBytes(payload);
         _ = EmberMugMeta.TryFromBytes(payload);
         _ = EmberLedColor.TryFromBytes(payload);
         _ = EmberProtocolCodec.DecodeTemperatureUnit(payload);
         _ = EmberProtocolCodec.DecodeLiquidState(payload);
         _ = EmberProtocolCodec.DecodeLiquidLevel(payload);
         _ = EmberProtocolCodec.DecodeVolumeLevel(payload);
         _ = EmberProtocolCodec.DecodeBatteryVoltage(payload);
         _ = EmberProtocolCodec.DecodePushEvent(payload);
         _ = EmberProtocolCodec.DecodeMugName(payload);
         _ = EmberProtocolCodec.DecodeDsk(payload);
         _ = EmberProtocolCodec.DecodeUdsk(payload);

         DateTimeOffset? dateTime = EmberProtocolCodec.DecodeDateTimeZone(payload);
         if(dateTime is not null)
         {
            Assert.InRange(dateTime.Value.Offset.TotalHours, -14.0, 14.0);
         }

         ushort companyId = (iteration % 3) switch
         {
            0 => EmberUuids.EmberCompanyId,
            1 => EmberUuids.TestingCompanyId,
            _ => (ushort)rng.Next(0, ushort.MaxValue),
         };
         EmberModelInfo modelInfo = EmberProtocolCodec.DecodeModelInfo(companyId, payload, EmberUuids.AllServices, "FuzzMug");
         Assert.NotEmpty(modelInfo.DisplayName);

         Guid characteristicUuid = allCharacteristicUuids[iteration % allCharacteristicUuids.Length];
         string description = EmberProtocolCodec.DescribeCharacteristicValue(characteristicUuid, payload);
         Assert.NotNull(description);
      }
   }



   /// <summary>Fuzzes string validators and hex colour parsers to reject unsafe or malformed text without throwing.</summary>
   [Fact]
   public void StringParsers_RejectUnsafeAndMalformedInputsSafely()
   {
      var rng = new Random(991234);
      char[] alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789#-\0\r\n\t<>\"';:/\\{}[]()!@$%^&*~` ".ToCharArray();

      for(int iteration = 0; iteration < 1000; iteration++)
      {
         int length = rng.Next(0, 40);
         char[] chars = new char[length];
         for(int index = 0; index < length; index++)
         {
            chars[index] = alphabet[rng.Next(alphabet.Length)];
         }

         string sample = new(chars);
         if(EmberProtocolCodec.IsValidMugName(sample))
         {
            Assert.InRange(sample.Length, 1, 16);
            Assert.DoesNotContain('\0', sample);
            Assert.DoesNotContain('\r', sample);
            Assert.DoesNotContain('\n', sample);
            Assert.NotEmpty(EmberProtocolCodec.EncodeMugName(sample));
         }

         if(EmberLedColor.TryParseHex(sample, out EmberLedColor parsed))
         {
            Assert.Equal(7, parsed.ToHex().Length);
            Assert.Equal(9, parsed.ToRgbaHex().Length);
         }

         if(EmberProtocolCodec.TryParseHexBytes(sample, out byte[] rawBytes))
         {
            Assert.InRange(rawBytes.Length, 1, 64);
         }
      }
   }
}

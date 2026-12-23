/*
 * Copyright (c) 2026 James Maes
 * SPDX-License-Identifier: MIT
 */

using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using PerfectCup.Windows.Core.Ember;


namespace PerfectCup.Windows.Core.Tests;

/// <summary>Unit tests covering Ember BLE UUIDs, data structs, and <see cref="EmberProtocolCodec"/>.</summary>
public class EmberProtocolCodecTests
{
   /// <summary>UUID helpers identify Ember services and map all 20 characteristic kinds cleanly.</summary>
   [Fact]
   public void Uuids_MapAllServicesAndCharacteristics()
   {
      Assert.Equal(3, EmberUuids.AllServices.Count);
      Assert.Equal(2, EmberUuids.TravelMugServices.Count);
      Assert.True(EmberUuids.IsEmberService(EmberUuids.StandardService));
      Assert.True(EmberUuids.IsEmberService(EmberUuids.TravelMugService));
      Assert.True(EmberUuids.IsEmberService(EmberUuids.TravelMugServiceAlt));
      Assert.False(EmberUuids.IsEmberService(Guid.Empty));

      foreach(EmberCharacteristicKind kind in Enum.GetValues<EmberCharacteristicKind>())
      {
         Guid uuid = EmberUuids.ForCharacteristic(kind);
         Assert.Equal(kind, EmberUuids.TryGetCharacteristicKind(uuid));
         Assert.NotEqual(uuid.ToString("D"), EmberUuids.GetCharacteristicName(uuid), StringComparer.Ordinal);
      }

      Guid unknown = new("11111111-2222-3333-4444-555555555555");
      Assert.Null(EmberUuids.TryGetCharacteristicKind(unknown));
      Assert.Equal(unknown.ToString("D"), EmberUuids.GetCharacteristicName(unknown));
   }



   /// <summary>Temperature encode/decode round trips Celsius values, heater-off (0), and Fahrenheit conversions.</summary>
   [Fact]
   public void Temperature_EncodesDecodesAndFormats()
   {
      Assert.Null(EmberProtocolCodec.DecodeTemperatureCelsius([0x10]));

      byte[] encoded = EmberProtocolCodec.EncodeTargetTemperatureCelsius(57.5);
      Assert.Equal(57.5, EmberProtocolCodec.DecodeTemperatureCelsius(encoded));

      byte[] heaterOff = EmberProtocolCodec.EncodeTargetTemperatureCelsius(0);
      Assert.Equal(0.0, EmberProtocolCodec.DecodeTemperatureCelsius(heaterOff));

      Assert.Throws<ArgumentOutOfRangeException>(() => EmberProtocolCodec.EncodeTargetTemperatureCelsius(48.9));
      Assert.Throws<ArgumentOutOfRangeException>(() => EmberProtocolCodec.EncodeTargetTemperatureCelsius(63.1));

      Assert.Equal(131.0, EmberProtocolCodec.CelsiusToFahrenheit(55.0), 4);
      Assert.Equal(55.0, EmberProtocolCodec.FahrenheitToCelsius(131.0), 4);
      Assert.Equal("55.0°C", EmberProtocolCodec.FormatTemperature(55.0, EmberTemperatureUnit.Celsius, includeDecimal: true));
      Assert.Equal("55°C", EmberProtocolCodec.FormatTemperature(55.0, EmberTemperatureUnit.Celsius, includeDecimal: false));
      Assert.Equal("131.0°F", EmberProtocolCodec.FormatTemperature(55.0, EmberTemperatureUnit.Fahrenheit, includeDecimal: true));
      Assert.Equal("131°F", EmberProtocolCodec.FormatTemperature(55.0, EmberTemperatureUnit.Fahrenheit, includeDecimal: false));
   }



   /// <summary>Temperature unit, liquid state, liquid level, volume, and battery voltage decode all valid and edge inputs.</summary>
   [Fact]
   public void ScalarCharacteristics_DecodeAndEncodeCorrectly()
   {
      Assert.Null(EmberProtocolCodec.DecodeTemperatureUnit([]));
      Assert.Equal(EmberTemperatureUnit.Celsius, EmberProtocolCodec.DecodeTemperatureUnit([0]));
      Assert.Equal(EmberTemperatureUnit.Fahrenheit, EmberProtocolCodec.DecodeTemperatureUnit([1]));
      Assert.Equal([0], EmberProtocolCodec.EncodeTemperatureUnit(EmberTemperatureUnit.Celsius));
      Assert.Equal([1], EmberProtocolCodec.EncodeTemperatureUnit(EmberTemperatureUnit.Fahrenheit));

      Assert.Equal(EmberLiquidState.Unknown, EmberProtocolCodec.DecodeLiquidState([]));
      Assert.Equal(EmberLiquidState.Standby, EmberProtocolCodec.DecodeLiquidState([0]));
      Assert.Equal(EmberLiquidState.Empty, EmberProtocolCodec.DecodeLiquidState([1]));
      Assert.Equal(EmberLiquidState.Filling, EmberProtocolCodec.DecodeLiquidState([2]));
      Assert.Equal(EmberLiquidState.ColdNoTempControl, EmberProtocolCodec.DecodeLiquidState([3]));
      Assert.Equal(EmberLiquidState.Cooling, EmberProtocolCodec.DecodeLiquidState([4]));
      Assert.Equal(EmberLiquidState.Heating, EmberProtocolCodec.DecodeLiquidState([5]));
      Assert.Equal(EmberLiquidState.TargetTemperature, EmberProtocolCodec.DecodeLiquidState([6]));
      Assert.Equal(EmberLiquidState.WarmNoTempControl, EmberProtocolCodec.DecodeLiquidState([7]));
      Assert.Equal(EmberLiquidState.Unknown, EmberProtocolCodec.DecodeLiquidState([99]));

      Assert.Equal("Standby", EmberProtocolCodec.FormatLiquidState(EmberLiquidState.Standby));
      Assert.Equal("Empty", EmberProtocolCodec.FormatLiquidState(EmberLiquidState.Empty));
      Assert.Equal("Filling", EmberProtocolCodec.FormatLiquidState(EmberLiquidState.Filling));
      Assert.Equal("Cold (No Control)", EmberProtocolCodec.FormatLiquidState(EmberLiquidState.ColdNoTempControl));
      Assert.Equal("Cooling", EmberProtocolCodec.FormatLiquidState(EmberLiquidState.Cooling));
      Assert.Equal("Heating", EmberProtocolCodec.FormatLiquidState(EmberLiquidState.Heating));
      Assert.Equal("At Target", EmberProtocolCodec.FormatLiquidState(EmberLiquidState.TargetTemperature));
      Assert.Equal("Warm (No Control)", EmberProtocolCodec.FormatLiquidState(EmberLiquidState.WarmNoTempControl));
      Assert.Equal("Unknown", EmberProtocolCodec.FormatLiquidState(EmberLiquidState.Unknown));

      Assert.Null(EmberProtocolCodec.DecodeLiquidLevel([]));
      Assert.Equal(15, EmberProtocolCodec.DecodeLiquidLevel([15]));
      Assert.Equal(50, EmberProtocolCodec.LiquidLevelToPercent(15, EmberDeviceType.Mug));
      Assert.Equal(75, EmberProtocolCodec.LiquidLevelToPercent(75, EmberDeviceType.TravelMug));

      Assert.Null(EmberProtocolCodec.DecodeVolumeLevel([]));
      Assert.Equal(EmberVolumeLevel.Low, EmberProtocolCodec.DecodeVolumeLevel([0]));
      Assert.Equal(EmberVolumeLevel.Medium, EmberProtocolCodec.DecodeVolumeLevel([1]));
      Assert.Equal(EmberVolumeLevel.High, EmberProtocolCodec.DecodeVolumeLevel([2]));
      Assert.Null(EmberProtocolCodec.DecodeVolumeLevel([3]));
      Assert.Equal([2], EmberProtocolCodec.EncodeVolumeLevel(EmberVolumeLevel.High));

      Assert.Null(EmberProtocolCodec.DecodeBatteryVoltage([]));
      Assert.Equal(42, EmberProtocolCodec.DecodeBatteryVoltage([42, 0x01]));
   }



   /// <summary>Push events decode codes 1 through 9 and fall back to Unknown.</summary>
   [Fact]
   public void PushEvent_DecodesAllKnownCodes()
   {
      Assert.Equal(EmberPushEventKind.Unknown, EmberProtocolCodec.DecodePushEvent([]));
      Assert.Equal(EmberPushEventKind.BatteryChanged, EmberProtocolCodec.DecodePushEvent([1]));
      Assert.Equal(EmberPushEventKind.ChargerConnected, EmberProtocolCodec.DecodePushEvent([2]));
      Assert.Equal(EmberPushEventKind.ChargerDisconnected, EmberProtocolCodec.DecodePushEvent([3]));
      Assert.Equal(EmberPushEventKind.TargetTemperatureChanged, EmberProtocolCodec.DecodePushEvent([4]));
      Assert.Equal(EmberPushEventKind.DrinkTemperatureChanged, EmberProtocolCodec.DecodePushEvent([5]));
      Assert.Equal(EmberPushEventKind.AuthInfoNotFound, EmberProtocolCodec.DecodePushEvent([6]));
      Assert.Equal(EmberPushEventKind.LiquidLevelChanged, EmberProtocolCodec.DecodePushEvent([7]));
      Assert.Equal(EmberPushEventKind.LiquidStateChanged, EmberProtocolCodec.DecodePushEvent([8]));
      Assert.Equal(EmberPushEventKind.BatteryVoltageStateChanged, EmberProtocolCodec.DecodePushEvent([9]));
      Assert.Equal(EmberPushEventKind.Unknown, EmberProtocolCodec.DecodePushEvent([200]));
   }



   /// <summary>Mug name, DSK, UDSK, and DateTimeZone encode and decode accurately.</summary>
   [Fact]
   public void TextAndTimestampCharacteristics_RoundTrip()
   {
      Assert.Equal("", EmberProtocolCodec.DecodeMugName([]));
      Assert.Equal("Desk Mug", EmberProtocolCodec.DecodeMugName("Desk Mug\0\0"u8));
      Assert.True(EmberProtocolCodec.IsValidMugName("Desk Mug #1"));
      Assert.False(EmberProtocolCodec.IsValidMugName(""));
      Assert.False(EmberProtocolCodec.IsValidMugName(new string('A', 17)));
      Assert.False(EmberProtocolCodec.IsValidMugName("Café"));
      Assert.Equal("Desk Mug"u8.ToArray(), EmberProtocolCodec.EncodeMugName("Desk Mug"));
      Assert.Throws<ArgumentException>(() => EmberProtocolCodec.EncodeMugName("TooLongMugName123"));

      Assert.Equal("", EmberProtocolCodec.DecodeDsk([]));
      Assert.Equal(Convert.ToBase64String([1, 2, 3]), EmberProtocolCodec.DecodeDsk([1, 2, 3]));
      Assert.Null(EmberProtocolCodec.DecodeUdsk([]));
      Assert.Null(EmberProtocolCodec.DecodeUdsk(new byte[20]));
      byte[] encodedUdsk = EmberProtocolCodec.EncodeUdsk("ABCDEF123456");
      Assert.NotNull(EmberProtocolCodec.DecodeUdsk(encodedUdsk));
      Assert.Throws<ArgumentException>(() => EmberProtocolCodec.EncodeUdsk(" "));

      Assert.Null(EmberProtocolCodec.DecodeDateTimeZone([1, 2, 3]));
      Assert.Null(EmberProtocolCodec.DecodeDateTimeZone([0, 0, 0, 0, 0]));

      var localTime = new DateTimeOffset(2026, 6, 15, 14, 30, 0, TimeSpan.FromHours(-5));
      byte[] encodedTime = EmberProtocolCodec.EncodeDateTimeZone(localTime);
      Assert.Equal(localTime, EmberProtocolCodec.DecodeDateTimeZone(encodedTime));

      byte[] unsetTz = [encodedTime[0], encodedTime[1], encodedTime[2], encodedTime[3], 0x80];
      Assert.Equal(localTime.ToUniversalTime(), EmberProtocolCodec.DecodeDateTimeZone(unsetTz));

      byte[] outOfRangeTz = [encodedTime[0], encodedTime[1], encodedTime[2], encodedTime[3], 50];
      Assert.Equal(localTime.ToUniversalTime(), EmberProtocolCodec.DecodeDateTimeZone(outOfRangeTz));
   }



   /// <summary>Battery, firmware, mug meta, and LED colour structs handle valid and malformed byte spans.</summary>
   [Fact]
   public void StructuredPayloads_DecodeValidAndMalformedSpans()
   {
      Assert.Null(EmberBatteryInfo.TryFromBytes([50]));
      EmberBatteryInfo? basicBattery = EmberBatteryInfo.TryFromBytes([80, 0]);
      Assert.Equal(new EmberBatteryInfo(80, false, null), basicBattery);

      byte[] fullBatteryBytes = [120, 1, 0x00, 0x00];
      BinaryPrimitives.WriteUInt16LittleEndian(fullBatteryBytes.AsSpan(2, 2), 3425);
      Assert.Equal(new EmberBatteryInfo(100, true, 34.25), EmberBatteryInfo.TryFromBytes(fullBatteryBytes));

      byte[] invalidTempBattery = [60, 1, 0xFF, 0xFF];
      Assert.Equal(new EmberBatteryInfo(60, true, null), EmberBatteryInfo.TryFromBytes(invalidTempBattery));

      Assert.Null(EmberFirmwareInfo.TryFromBytes([1, 2, 3]));
      byte[] fwBytes = [0x7C, 0x01, 0x0E, 0x00, 0x15, 0x00];
      Assert.Equal(new EmberFirmwareInfo(380, 14, 21), EmberFirmwareInfo.TryFromBytes(fwBytes));

      Assert.Null(EmberMugMeta.TryFromBytes([1, 2, 3, 4, 5, 6]));
      byte[] mug2Meta = [1, 2, 3, 4, 5, 6, (byte)'-', .. Encoding.UTF8.GetBytes("SN12345\0")];
      EmberMugMeta? decodedMug2 = EmberMugMeta.TryFromBytes(mug2Meta);
      Assert.NotNull(decodedMug2);
      Assert.Equal("SN12345", decodedMug2.Value.SerialNumber);

      byte[] mug3Meta = [1, 2, 3, 4, 5, 6, .. Encoding.UTF8.GetBytes("M3SERIAL")];
      EmberMugMeta? decodedMug3 = EmberMugMeta.TryFromBytes(mug3Meta);
      Assert.NotNull(decodedMug3);
      Assert.Equal("M3SERIAL", decodedMug3.Value.SerialNumber);

      byte[] sepOnlyMeta = [1, 2, 3, 4, 5, 6, (byte)'-'];
      Assert.Equal("", EmberMugMeta.TryFromBytes(sepOnlyMeta)!.Value.SerialNumber);

      Assert.Null(EmberLedColor.TryFromBytes([1, 2, 3]));
      EmberLedColor color = EmberLedColor.TryFromBytes([0x12, 0x34, 0x56, 0x78])!.Value;
      Assert.Equal("#123456", color.ToHex());
      Assert.Equal("#12345678", color.ToRgbaHex());
      Assert.Equal([0x12, 0x34, 0x56, 0x78], color.ToBytes());

      Assert.True(EmberLedColor.TryParseHex("#C2410C", out EmberLedColor parsedRgb));
      Assert.Equal(new EmberLedColor(0xC2, 0x41, 0x0C, 0xFF), parsedRgb);
      Assert.True(EmberLedColor.TryParseHex("11223344", out EmberLedColor parsedRgba));
      Assert.Equal(new EmberLedColor(0x11, 0x22, 0x33, 0x44), parsedRgba);
      Assert.False(EmberLedColor.TryParseHex("", out _));
      Assert.False(EmberLedColor.TryParseHex("#12345", out _));
      Assert.False(EmberLedColor.TryParseHex("#GGGGGG", out _));
      Assert.False(EmberLedColor.TryParseHex("#112233GG", out _));
   }



   /// <summary>Model detection decodes 4-byte manufacturer payloads and exposes metadata for every model.</summary>
   [Fact]
   public void DecodeModelInfo_DecodesModernFourByteAdvertisements()
   {
      EmberModelInfo mug3_10 = EmberProtocolCodec.DecodeModelInfo(EmberUuids.EmberCompanyId, [0, 1, 5, 1], [], null);
      Assert.Equal(EmberDeviceModel.Mug3TenOz, mug3_10.Model);
      Assert.Equal(EmberDeviceColour.Black, mug3_10.Colour);
      Assert.Equal("Ember Mug 3 (10oz)", mug3_10.DisplayName);
      Assert.Equal("CM2510", mug3_10.ModelCode);
      Assert.Equal(295, mug3_10.CapacityMl);
      Assert.False(mug3_10.SupportsName);
      Assert.True(mug3_10.SupportsLedColor);
      Assert.False(mug3_10.SupportsVolumeLevel);

      EmberModelInfo mug3_14 = EmberProtocolCodec.DecodeModelInfo(EmberUuids.EmberCompanyId, [0, 2, 5, 2], [], null);
      Assert.Equal(EmberDeviceModel.Mug3FourteenOz, mug3_14.Model);
      Assert.Equal(EmberDeviceColour.White, mug3_14.Colour);
      Assert.Equal(414, mug3_14.CapacityMl);

      Assert.Equal(EmberDeviceModel.Mug1TenOz, EmberProtocolCodec.DecodeModelInfo(EmberUuids.EmberCompanyId, [0, 1, 1, 3], [], null).Model);
      Assert.Equal(EmberDeviceModel.Mug2TenOz, EmberProtocolCodec.DecodeModelInfo(EmberUuids.EmberCompanyId, [0, 1, 2, 8], [], null).Model);
      Assert.Equal(EmberDeviceModel.Mug1FourteenOz, EmberProtocolCodec.DecodeModelInfo(EmberUuids.EmberCompanyId, [0, 2, 1, 14], [], null).Model);
      Assert.Equal(EmberDeviceModel.Mug2FourteenOz, EmberProtocolCodec.DecodeModelInfo(EmberUuids.EmberCompanyId, [0, 120, 2, 51], [], null).Model);
      Assert.Equal(EmberDeviceModel.TravelMug12Oz, EmberProtocolCodec.DecodeModelInfo(EmberUuids.EmberCompanyId, [0, 3, 2, 1], [], null).Model);
      Assert.Equal(EmberDeviceModel.Cup6Oz, EmberProtocolCodec.DecodeModelInfo(EmberUuids.EmberCompanyId, [0, 8, 2, 1], [], null).Model);
      Assert.Equal(EmberDeviceModel.Tumbler16Oz, EmberProtocolCodec.DecodeModelInfo(EmberUuids.EmberCompanyId, [0, 9, 2, 1], [], null).Model);
      Assert.Equal(EmberDeviceModel.Unknown, EmberProtocolCodec.DecodeModelInfo(EmberUuids.EmberCompanyId, [0, 99, 2, 99], [], null).Model);

      foreach(EmberDeviceModel model in Enum.GetValues<EmberDeviceModel>())
      {
         var info = new EmberModelInfo(model, EmberDeviceColour.Unknown);
         Assert.NotEmpty(info.DisplayName);
         Assert.NotEmpty(info.ModelCode);
         _ = info.CapacityMl;
         _ = info.DeviceType;
         _ = info.SupportsName;
         _ = info.SupportsLedColor;
         _ = info.SupportsVolumeLevel;
      }
   }



   /// <summary>Model detection decodes legacy short manufacturer payloads, service UUIDs, and name fallbacks.</summary>
   [Fact]
   public void DecodeModelInfo_DecodesLegacyShortAndFallbackAdvertisements()
   {
      Assert.Equal(EmberDeviceModel.TravelMug12Oz, EmberProtocolCodec.DecodeModelInfo(EmberUuids.EmberCompanyId, [1], [EmberUuids.TravelMugService], null).Model);
      Assert.Equal(EmberDeviceModel.Mug1TenOz, EmberProtocolCodec.DecodeModelInfo(EmberUuids.TestingCompanyId, [1], [], null).Model);
      Assert.Equal(EmberDeviceModel.Mug1FourteenOz, EmberProtocolCodec.DecodeModelInfo(EmberUuids.EmberCompanyId, [65], [], null).Model);
      Assert.Equal(EmberDeviceModel.Mug2FourteenOz, EmberProtocolCodec.DecodeModelInfo(EmberUuids.EmberCompanyId, [unchecked((byte)-51)], [], null).Model);
      Assert.Equal(EmberDeviceColour.Sandstone, EmberProtocolCodec.DecodeModelInfo(EmberUuids.EmberCompanyId, [unchecked((byte)-51)], [], null).Colour);
      Assert.Equal(EmberDeviceModel.Cup6Oz, EmberProtocolCodec.DecodeModelInfo(EmberUuids.EmberCompanyId, [unchecked((byte)-60)], [], null).Model);
      Assert.Equal(EmberDeviceColour.RoseGold, EmberProtocolCodec.DecodeModelInfo(EmberUuids.EmberCompanyId, [unchecked((byte)-60)], [], null).Colour);
      Assert.Equal(EmberDeviceModel.Mug2TenOz, EmberProtocolCodec.DecodeModelInfo(EmberUuids.EmberCompanyId, [unchecked((byte)-122)], [], null).Model);
      Assert.Equal(EmberDeviceColour.Gold, EmberProtocolCodec.DecodeModelInfo(EmberUuids.EmberCompanyId, [unchecked((byte)-122)], [], null).Colour);
      Assert.Equal(EmberDeviceColour.StainlessSteel, EmberProtocolCodec.DecodeModelInfo(EmberUuids.EmberCompanyId, [unchecked((byte)-123)], [], null).Colour);
      Assert.Equal(EmberDeviceColour.Blue, EmberProtocolCodec.DecodeModelInfo(EmberUuids.EmberCompanyId, [unchecked((byte)-57)], [], null).Colour);
      Assert.Equal(EmberDeviceColour.Grey, EmberProtocolCodec.DecodeModelInfo(EmberUuids.EmberCompanyId, [unchecked((byte)-55)], [], null).Colour);
      Assert.Equal(EmberDeviceColour.SageGreen, EmberProtocolCodec.DecodeModelInfo(EmberUuids.EmberCompanyId, [unchecked((byte)-52)], [], null).Colour);
      Assert.Equal(EmberDeviceModel.Unknown, EmberProtocolCodec.DecodeModelInfo(EmberUuids.EmberCompanyId, [0x01, 0x02], [], null).Model);

      Assert.Equal(EmberDeviceModel.TravelMug12Oz, EmberProtocolCodec.DecodeModelInfo(null, [], [EmberUuids.TravelMugServiceAlt], null).Model);
      Assert.Equal(EmberDeviceModel.TravelMug12Oz, EmberProtocolCodec.DecodeModelInfo(null, [], [], "Ember Travel Mug").Model);
      Assert.Equal(EmberDeviceModel.Cup6Oz, EmberProtocolCodec.DecodeModelInfo(null, [], [], "Ember Cup").Model);
      Assert.Equal(EmberDeviceModel.Unknown, EmberProtocolCodec.DecodeModelInfo(null, [], [], "Ember Ceramic").Model);
      Assert.Equal(EmberDeviceModel.Unknown, EmberProtocolCodec.DecodeModelInfo(null, [], [], "").Model);
   }



   /// <summary>DescribeCharacteristicValue formats every known and unknown characteristic for the debugger.</summary>
   [Fact]
   public void DescribeCharacteristicValue_HandlesEveryCharacteristicAndMalformedInputs()
   {
      Assert.Equal("(empty)", EmberProtocolCodec.DescribeCharacteristicValue(EmberUuids.MugName, []));
      Assert.Equal("Desk Mug", EmberProtocolCodec.DescribeCharacteristicValue(EmberUuids.MugName, "Desk Mug"u8));
      Assert.Equal("Off (0.0°C)", EmberProtocolCodec.DescribeCharacteristicValue(EmberUuids.TargetTemperature, [0, 0]));
      Assert.Equal("55.0°C", EmberProtocolCodec.DescribeCharacteristicValue(EmberUuids.CurrentTemperature, EmberProtocolCodec.EncodeTargetTemperatureCelsius(55.0)));
      Assert.Equal("01", EmberProtocolCodec.DescribeCharacteristicValue(EmberUuids.CurrentTemperature, [1]));
      Assert.Equal("Fahrenheit (°F)", EmberProtocolCodec.DescribeCharacteristicValue(EmberUuids.TemperatureUnit, [1]));
      Assert.Equal("Celsius (°C)", EmberProtocolCodec.DescribeCharacteristicValue(EmberUuids.TemperatureUnit, [0]));
      Assert.Equal("24 (raw)", EmberProtocolCodec.DescribeCharacteristicValue(EmberUuids.LiquidLevel, [24]));
      Assert.Contains("2026-", EmberProtocolCodec.DescribeCharacteristicValue(EmberUuids.DateTimeAndZone, EmberProtocolCodec.EncodeDateTimeZone(new DateTimeOffset(2026, 5, 1, 12, 0, 0, TimeSpan.Zero))), StringComparison.Ordinal);
      Assert.Equal("01 02", EmberProtocolCodec.DescribeCharacteristicValue(EmberUuids.DateTimeAndZone, [1, 2]));
      Assert.Equal("80% (Charging, 32.0°C)", EmberProtocolCodec.DescribeCharacteristicValue(EmberUuids.Battery, [80, 1, 0x80, 0x0C]));
      Assert.Equal("80% (Battery)", EmberProtocolCodec.DescribeCharacteristicValue(EmberUuids.Battery, [80, 0]));
      Assert.Equal("80", EmberProtocolCodec.DescribeCharacteristicValue(EmberUuids.Battery, [0x80]));
      Assert.Equal("Heating", EmberProtocolCodec.DescribeCharacteristicValue(EmberUuids.LiquidState, [5]));
      Assert.Equal("High", EmberProtocolCodec.DescribeCharacteristicValue(EmberUuids.Volume, [2]));
      Assert.Equal("09", EmberProtocolCodec.DescribeCharacteristicValue(EmberUuids.Volume, [9]));
      Assert.Equal("FW 380 / HW 14 / BL 21", EmberProtocolCodec.DescribeCharacteristicValue(EmberUuids.Firmware, [0x7C, 0x01, 0x0E, 0x00, 0x15, 0x00]));
      Assert.Equal("01 02", EmberProtocolCodec.DescribeCharacteristicValue(EmberUuids.Firmware, [1, 2]));
      Assert.Contains("SN999", EmberProtocolCodec.DescribeCharacteristicValue(EmberUuids.MugId, [1, 2, 3, 4, 5, 6, (byte)'-', .. "SN999"u8]), StringComparison.Ordinal);
      Assert.Equal("01 02", EmberProtocolCodec.DescribeCharacteristicValue(EmberUuids.MugId, [1, 2]));
      Assert.Equal(Convert.ToBase64String([1, 2]), EmberProtocolCodec.DescribeCharacteristicValue(EmberUuids.Dsk, [1, 2]));
      Assert.Equal("(unset)", EmberProtocolCodec.DescribeCharacteristicValue(EmberUuids.Udsk, new byte[20]));
      Assert.Contains("Byte0=12", EmberProtocolCodec.DescribeCharacteristicValue(EmberUuids.ControlRegisterData, [12, 34]), StringComparison.Ordinal);
      Assert.Equal("DrinkTemperatureChanged", EmberProtocolCodec.DescribeCharacteristicValue(EmberUuids.PushEvent, [5]));
      Assert.Equal("#112233FF", EmberProtocolCodec.DescribeCharacteristicValue(EmberUuids.LedColor, [0x11, 0x22, 0x33, 0xFF]));
      Assert.Equal("11 22", EmberProtocolCodec.DescribeCharacteristicValue(EmberUuids.LedColor, [0x11, 0x22]));
      Assert.Equal("AA BB", EmberProtocolCodec.DescribeCharacteristicValue(EmberUuids.Statistics, [0xAA, 0xBB]));
      Assert.Equal("", EmberProtocolCodec.FormatHex([]));
      Assert.Equal("E8:B4:C8:00:14:02", EmberProtocolCodec.FormatBluetoothAddress(0xE8B4C8001402UL));

      Assert.True(EmberProtocolCodec.TryParseHexBytes("8E 16", out byte[] parsedBytes));
      Assert.Equal([0x8E, 0x16], parsedBytes);
      Assert.True(EmberProtocolCodec.TryParseHexBytes("aa:bb-cc\tdd", out byte[] delimited));
      Assert.Equal([0xAA, 0xBB, 0xCC, 0xDD], delimited);
      Assert.False(EmberProtocolCodec.TryParseHexBytes("", out _));
      Assert.False(EmberProtocolCodec.TryParseHexBytes("   ", out _));
      Assert.False(EmberProtocolCodec.TryParseHexBytes("A", out _));
      Assert.False(EmberProtocolCodec.TryParseHexBytes("ZZ", out _));
      Assert.False(EmberProtocolCodec.TryParseHexBytes(new string('A', 130), out _));
      Assert.False(EmberProtocolCodec.IsValidMugName("Mug\n"));
   }



   /// <summary>Loads and executes every canonical vector in shared/protocol/ember-vectors.json.</summary>
   [Fact]
   public void CanonicalSharedProtocolVectors_MatchCodecExactly()
   {
      string vectorPath = LocateSharedVectorsPath();
      using var doc = JsonDocument.Parse(File.ReadAllText(vectorPath));
      JsonElement root = doc.RootElement;

      JsonElement services = root.GetProperty("services");
      Assert.Equal(EmberUuids.StandardService, Guid.Parse(services.GetProperty("standard").GetString()!));
      Assert.Equal(EmberUuids.TravelMugService, Guid.Parse(services.GetProperty("travelMug").GetString()!));
      Assert.Equal(EmberUuids.TravelMugServiceAlt, Guid.Parse(services.GetProperty("travelMugAlt").GetString()!));

      foreach(JsonElement vec in root.GetProperty("temperatureVectors").EnumerateArray())
      {
         Assert.True(EmberProtocolCodec.TryParseHexBytes(vec.GetProperty("hex").GetString()!, out byte[] bytes));
         double expected = vec.GetProperty("celsius").GetDouble();
         Assert.Equal(expected, EmberProtocolCodec.DecodeTemperatureCelsius(bytes));
         Assert.Equal(bytes, EmberProtocolCodec.EncodeTargetTemperatureCelsius(expected));
      }

      foreach(JsonElement vec in root.GetProperty("batteryVectors").EnumerateArray())
      {
         Assert.True(EmberProtocolCodec.TryParseHexBytes(vec.GetProperty("hex").GetString()!, out byte[] bytes));
         EmberBatteryInfo? info = EmberBatteryInfo.TryFromBytes(bytes);
         Assert.NotNull(info);
         Assert.Equal(vec.GetProperty("percent").GetInt32(), info.Value.Percent);
         Assert.Equal(vec.GetProperty("onChargingBase").GetBoolean(), info.Value.OnChargingBase);
         JsonElement tempProp = vec.GetProperty("temperatureCelsius");
         Assert.Equal(tempProp.ValueKind == JsonValueKind.Null ? null : tempProp.GetDouble(), info.Value.TemperatureCelsius);
      }

      foreach(JsonElement vec in root.GetProperty("firmwareVectors").EnumerateArray())
      {
         Assert.True(EmberProtocolCodec.TryParseHexBytes(vec.GetProperty("hex").GetString()!, out byte[] bytes));
         EmberFirmwareInfo? fw = EmberFirmwareInfo.TryFromBytes(bytes);
         Assert.NotNull(fw);
         Assert.Equal(vec.GetProperty("firmwareVersion").GetInt32(), fw.Value.FirmwareVersion);
         Assert.Equal(vec.GetProperty("hardwareVersion").GetInt32(), fw.Value.HardwareVersion);
         Assert.Equal(vec.GetProperty("bootloaderVersion").GetInt32(), fw.Value.BootloaderVersion);
      }

      foreach(JsonElement vec in root.GetProperty("mugMetaVectors").EnumerateArray())
      {
         Assert.True(EmberProtocolCodec.TryParseHexBytes(vec.GetProperty("hex").GetString()!, out byte[] bytes));
         EmberMugMeta? meta = EmberMugMeta.TryFromBytes(bytes);
         Assert.NotNull(meta);
         Assert.Equal(vec.GetProperty("mugIdBase64").GetString(), meta.Value.MugId);
         Assert.Equal(vec.GetProperty("serialNumber").GetString(), meta.Value.SerialNumber);
      }

      foreach(JsonElement vec in root.GetProperty("ledColorVectors").EnumerateArray())
      {
         Assert.True(EmberProtocolCodec.TryParseHexBytes(vec.GetProperty("hex").GetString()!, out byte[] bytes));
         EmberLedColor? led = EmberLedColor.TryFromBytes(bytes);
         Assert.NotNull(led);
         Assert.Equal(vec.GetProperty("rgbaHex").GetString(), led.Value.ToRgbaHex());
      }
   }



   /// <summary>Walks upward from the test assembly directory to locate shared/protocol/ember-vectors.json.</summary>
   private static string LocateSharedVectorsPath()
   {
      DirectoryInfo? current = new(AppContext.BaseDirectory);
      while(current is not null)
      {
         string candidate = Path.Combine(current.FullName, "shared", "protocol", "ember-vectors.json");
         if(File.Exists(candidate))
         {
            return candidate;
         }

         current = current.Parent;
      }

      throw new FileNotFoundException("Could not locate shared/protocol/ember-vectors.json.");
   }
}

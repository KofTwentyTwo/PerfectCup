// Copyright (c) 2026 James Maes (KofTwentyTwo)
// SPDX-License-Identifier: MIT

import Foundation

public enum EmberCodecError: Error, Sendable, Equatable {
   case targetTemperatureOutOfRange(Double)
   case invalidMugName
   case emptyUdsk
}

/// Stateless binary encoder and decoder for the Ember Mug Bluetooth LE GATT protocol.
/// Every decoder treats incoming BLE bytes as untrusted input and rejects malformed payloads without trapping.
public enum EmberProtocolCodec {
   private static let mug3Generation = 5
   private static let unsetTimezoneOffset: UInt8 = 0x80
   private static let maxMugNameLength = 16
   private static let allowedMugNameBytes: Set<UInt8> = {
      let allowed = "ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789,.[]#()!\"';:|-_+<>%= "
      return Set(allowed.utf8)
   }()

   public static func decodeTemperatureCelsius(_ data: Data) -> Double? {
      guard data.count >= 2 else { return nil }
      let bytes = [UInt8](data)
      let raw = UInt16(bytes[0]) | (UInt16(bytes[1]) << 8)
      return (Double(raw) * 0.01 * 100.0).rounded() / 100.0
   }

   public static func encodeTargetTemperatureCelsius(_ celsius: Double) throws -> Data {
      let valid = celsius == 0.0 || (celsius >= TemperaturePreset.minCelsius && celsius <= TemperaturePreset.maxCelsius)
      guard valid else {
         throw EmberCodecError.targetTemperatureOutOfRange(celsius)
      }
      let raw = UInt16((celsius * 100.0).rounded(.toNearestOrAwayFromZero))
      return Data([UInt8(raw & 0xFF), UInt8((raw >> 8) & 0xFF)])
   }

   public static func celsiusToFahrenheit(_ celsius: Double) -> Double {
      (celsius * 9.0 / 5.0) + 32.0
   }

   public static func fahrenheitToCelsius(_ fahrenheit: Double) -> Double {
      (fahrenheit - 32.0) * 5.0 / 9.0
   }

   public static func formatTemperature(
      _ celsius: Double,
      unit: EmberTemperatureUnit,
      includeDecimal: Bool = true
   ) -> String {
      let display = unit == .fahrenheit ? celsiusToFahrenheit(celsius) : celsius
      let suffix = unit.symbol
      if includeDecimal {
         return String(format: "%.1f%@", display, suffix)
      }
      let rounded = Int(display.rounded(.toNearestOrAwayFromZero))
      return "\(rounded)\(suffix)"
   }

   public static func decodeTemperatureUnit(_ data: Data) -> EmberTemperatureUnit? {
      guard let first = data.first else { return nil }
      return first == 1 ? .fahrenheit : .celsius
   }

   public static func encodeTemperatureUnit(_ unit: EmberTemperatureUnit) -> Data {
      Data([unit.rawValue])
   }

   public static func decodeLiquidState(_ data: Data) -> EmberLiquidState {
      guard let first = data.first else { return .unknown }
      return EmberLiquidState(rawValue: first) ?? .unknown
   }

   public static func formatLiquidState(_ state: EmberLiquidState) -> String {
      switch state {
      case .standby: return "Standby"
      case .empty: return "Empty"
      case .filling: return "Filling"
      case .coldNoTempControl: return "Cold (No Control)"
      case .cooling: return "Cooling"
      case .heating: return "Heating"
      case .targetTemperature: return "At Target"
      case .warmNoTempControl: return "Warm (No Control)"
      case .unknown: return "Unknown"
      }
   }

   public static func decodeLiquidLevel(_ data: Data) -> Int? {
      guard let first = data.first else { return nil }
      return Int(first)
   }

   public static func liquidLevelToPercent(_ rawLevel: Int, deviceType: EmberDeviceType) -> Int {
      let maxLevel = deviceType == .travelMug ? 100 : 30
      let clamped = min(max(rawLevel, 0), maxLevel)
      let scaled = Double(clamped) * 100.0 / Double(maxLevel)
      return Int(scaled.rounded(.toNearestOrAwayFromZero))
   }

   public static func decodeMugName(_ data: Data) -> String {
      guard !data.isEmpty else { return "" }
      var bytes = [UInt8](data)
      while bytes.last == 0 {
         bytes.removeLast()
      }
      return String(decoding: bytes, as: UTF8.self)
   }

   public static func isValidMugName(_ name: String?) -> Bool {
      guard let name else { return false }
      guard !name.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty else { return false }
      let utf8 = Array(name.utf8)
      guard !utf8.isEmpty && utf8.count <= maxMugNameLength else { return false }
      return utf8.allSatisfy { allowedMugNameBytes.contains($0) }
   }

   public static func encodeMugName(_ name: String) throws -> Data {
      guard isValidMugName(name) else {
         throw EmberCodecError.invalidMugName
      }
      return Data(name.utf8)
   }

   public static func decodeDateTimeZone(_ data: Data) -> (date: Date, timezoneOffsetHours: Int)? {
      guard data.count >= 4 else { return nil }
      let bytes = [UInt8](data)
      let unixSeconds = UInt32(bytes[0])
         | (UInt32(bytes[1]) << 8)
         | (UInt32(bytes[2]) << 16)
         | (UInt32(bytes[3]) << 24)
      guard unixSeconds != 0 else { return nil }
      let date = Date(timeIntervalSince1970: TimeInterval(unixSeconds))
      if bytes.count < 5 || bytes[4] == unsetTimezoneOffset {
         return (date, 0)
      }
      let offsetHours = Int(Int8(bitPattern: bytes[4]))
      if offsetHours < -14 || offsetHours > 14 {
         return (date, 0)
      }
      return (date, offsetHours)
   }

   public static func encodeDateTimeZone(_ date: Date, timeZone: TimeZone = .current) -> Data {
      let clampedSeconds = min(max(Int64(date.timeIntervalSince1970), 0), Int64(UInt32.max))
      let unix = UInt32(clampedSeconds)
      let rawHours = timeZone.secondsFromGMT(for: date) / 3600
      let offsetHours = Int8(min(max(rawHours, -14), 14))
      return Data([
         UInt8(unix & 0xFF),
         UInt8((unix >> 8) & 0xFF),
         UInt8((unix >> 16) & 0xFF),
         UInt8((unix >> 24) & 0xFF),
         UInt8(bitPattern: offsetHours)
      ])
   }

   public static func decodeDsk(_ data: Data) -> String {
      data.isEmpty ? "" : data.base64EncodedString()
   }

   public static func decodeUdsk(_ data: Data) -> String? {
      guard !data.isEmpty else { return nil }
      let allZero = data.allSatisfy { $0 == 0 }
      return allZero ? nil : data.base64EncodedString()
   }

   public static func encodeUdsk(_ udsk: String) throws -> Data {
      guard !udsk.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty else {
         throw EmberCodecError.emptyUdsk
      }
      let encoded = Data(udsk.utf8).base64EncodedString()
      return Data(encoded.utf8)
   }

   public static func decodeVolumeLevel(_ data: Data) -> EmberVolumeLevel? {
      guard let first = data.first else { return nil }
      return EmberVolumeLevel(rawValue: first)
   }

   public static func encodeVolumeLevel(_ level: EmberVolumeLevel) -> Data {
      Data([level.rawValue])
   }

   public static func decodeBatteryVoltage(_ data: Data) -> Int? {
      guard let first = data.first else { return nil }
      return Int(first)
   }

   public static func decodePushEvent(_ data: Data) -> EmberPushEventKind {
      guard let first = data.first else { return .unknown }
      return EmberPushEventKind(rawValue: first) ?? .unknown
   }

   public static func formatHex(_ data: Data) -> String {
      guard !data.isEmpty else { return "" }
      return data.map { String(format: "%02X", $0) }.joined(separator: " ")
   }

   public static func parseHexBytes(_ hexText: String?) -> Data? {
      guard let hexText else { return nil }
      let trimmed = hexText.trimmingCharacters(in: .whitespacesAndNewlines)
      guard !trimmed.isEmpty else { return nil }

      var digits: [Character] = []
      digits.reserveCapacity(trimmed.count)
      for ch in trimmed {
         if ch == " " || ch == ":" || ch == "-" || ch == "\t" {
            continue
         }
         guard ch.isHexDigit else { return nil }
         digits.append(ch)
      }

      guard !digits.isEmpty && (digits.count % 2) == 0 && digits.count <= 128 else {
         return nil
      }

      var result = Data()
      result.reserveCapacity(digits.count / 2)
      var index = 0
      while index < digits.count {
         guard let byte = UInt8(String(digits[index...(index + 1)]), radix: 16) else {
            return nil
         }
         result.append(byte)
         index += 2
      }
      return result
   }

   public static func decodeModelInfo(
      companyId: UInt16?,
      manufacturerData: Data,
      serviceUuids: [String],
      localName: String?
   ) -> EmberModelInfo {
      if (companyId == EmberUuids.emberCompanyId || companyId == EmberUuids.testingCompanyId) && !manufacturerData.isEmpty {
         let bytes = [UInt8](manufacturerData)
         if bytes.count < 4 {
            let signedId = readBigEndianSignedInt(bytes)
            let model = resolveModelFromSingleId(signedId, serviceUuids: serviceUuids)
            let colour = resolveColourFromId(signedId)
            return EmberModelInfo(model: model, colour: colour)
         }

         let modelId = Int(bytes[1])
         let generation = Int(bytes[2])
         let colourId = Int(bytes[3])
         return EmberModelInfo(
            model: resolveModelFromIdAndGeneration(modelId: modelId, generation: generation),
            colour: resolveColourFromId(colourId)
         )
      }

      return EmberModelInfo(model: guessModelFromName(localName, serviceUuids: serviceUuids), colour: .unknown)
   }

   public static func describeCharacteristicValue(
      uuid: String,
      data: Data,
      unit: EmberTemperatureUnit = .celsius
   ) -> String {
      guard !data.isEmpty else { return "(empty)" }
      switch EmberUuids.characteristicKind(for: uuid) {
      case .mugName:
         return decodeMugName(data)
      case .currentTemperature, .targetTemperature:
         if let temp = decodeTemperatureCelsius(data) {
            return temp == 0 ? "Off (0.0°C)" : formatTemperature(temp, unit: unit)
         }
         return formatHex(data)
      case .temperatureUnit:
         return decodeTemperatureUnit(data) == .fahrenheit ? "Fahrenheit (°F)" : "Celsius (°C)"
      case .liquidLevel:
         if let level = decodeLiquidLevel(data) {
            return "\(level) (raw)"
         }
         return formatHex(data)
      case .dateTimeAndZone:
         if let decoded = decodeDateTimeZone(data) {
            let formatter = ISO8601DateFormatter()
            formatter.timeZone = TimeZone(secondsFromGMT: decoded.timezoneOffsetHours * 3600)
            return formatter.string(from: decoded.date)
         }
         return formatHex(data)
      case .battery:
         if let battery = EmberBatteryInfo.fromBytes(data) {
            let coaster = battery.onChargingBase ? "Charging" : "Battery"
            if let temp = battery.temperatureCelsius {
               return String(format: "%d%% (%@, %.1f°C)", battery.percent, coaster, temp)
            }
            return "\(battery.percent)% (\(coaster))"
         }
         return formatHex(data)
      case .liquidState:
         return formatLiquidState(decodeLiquidState(data))
      case .volume:
         if let volume = decodeVolumeLevel(data) {
            return volume.displayName
         }
         return formatHex(data)
      case .firmware:
         if let fw = EmberFirmwareInfo.fromBytes(data) {
            return "FW \(fw.firmwareVersion) / HW \(fw.hardwareVersion) / BL \(fw.bootloaderVersion)"
         }
         return formatHex(data)
      case .mugId:
         if let meta = EmberMugMeta.fromBytes(data) {
            return "ID \(meta.mugId), S/N \(meta.serialNumber)"
         }
         return formatHex(data)
      case .dsk:
         return "(redacted)"
      case .udsk:
         return decodeUdsk(data) == nil ? "(unset)" : "(redacted)"
      case .controlRegisterData:
         if let voltage = decodeBatteryVoltage(data) {
            return "Byte0=\(voltage) (\(formatHex(data)))"
         }
         return formatHex(data)
      case .pushEvent:
         return "\(decodePushEvent(data))"
      case .ledColor:
         if let led = EmberLedColor.fromBytes(data) {
            return led.rgbaHex
         }
         return formatHex(data)
      default:
         return formatHex(data)
      }
   }

   private static func readBigEndianSignedInt(_ bytes: [UInt8]) -> Int {
      var value = Int(Int8(bitPattern: bytes[0]))
      for index in 1..<bytes.count {
         value = (value << 8) | Int(bytes[index])
      }
      return value
   }

   private static func resolveColourFromId(_ colourId: Int) -> EmberDeviceColour {
      switch colourId {
      case -127, -63, 1, 14, 65: return .black
      case -126, -62, 2, 130: return .white
      case -120, -117, -56, -53, 8, 11: return .red
      case -131, -125, -61, 3, 51, 83: return .copper
      case -124, -60: return .roseGold
      case -123, -59: return .stainlessSteel
      case -122: return .gold
      case -57: return .blue
      case -55: return .grey
      case -52: return .sageGreen
      case -51: return .sandstone
      default: return .unknown
      }
   }

   private static func resolveModelFromSingleId(_ modelId: Int, serviceUuids: [String]) -> EmberDeviceModel {
      if containsTravelMugService(serviceUuids) {
         return .travelMug12Oz
      }
      switch modelId {
      case 1, 2, 3: return .mug1TenOz
      case 65: return .mug1FourteenOz
      case -51, -59, -63, -61, -62, 120: return .mug2FourteenOz
      case -60: return .cup6Oz
      case -127, -126, -125, -124, -123, -122, -120, -117, -57, -56, -55, -53, -52, 83, 131:
         return .mug2TenOz
      default: return .unknown
      }
   }

   private static func resolveModelFromIdAndGeneration(modelId: Int, generation: Int) -> EmberDeviceModel {
      switch (modelId, generation) {
      case (1, mug3Generation): return .mug3TenOz
      case (2, mug3Generation): return .mug3FourteenOz
      case (1, ..<2): return .mug1TenOz
      case (1, 2...): return .mug2TenOz
      case (2, ..<2), (120, ..<2): return .mug1FourteenOz
      case (2, 2...), (120, 2...): return .mug2FourteenOz
      case (3, _): return .travelMug12Oz
      case (8, _): return .cup6Oz
      case (9, _): return .tumbler16Oz
      default: return .unknown
      }
   }

   private static func guessModelFromName(_ localName: String?, serviceUuids: [String]) -> EmberDeviceModel {
      if containsTravelMugService(serviceUuids) {
         return .travelMug12Oz
      }
      guard let localName, !localName.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty else {
         return .unknown
      }
      let lowered = localName.lowercased()
      if lowered.contains("travel") { return .travelMug12Oz }
      if lowered.contains("cup") { return .cup6Oz }
      return .unknown
   }

   private static func containsTravelMugService(_ serviceUuids: [String]) -> Bool {
      serviceUuids.contains { uuid in
         let normalized = uuid.lowercased()
         return normalized == EmberUuids.travelMugService || normalized == EmberUuids.travelMugServiceAlt
      }
   }
}

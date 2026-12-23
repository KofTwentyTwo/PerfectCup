// Copyright (c) 2026 James Maes (KofTwentyTwo)
// SPDX-License-Identifier: MIT

import Foundation

/// Known Ember Mug GATT characteristic identifiers (the 16-bit prefix of `EmberUuids`).
public enum EmberCharacteristicKind: Int, CaseIterable, Sendable, Codable {
   case mugName = 1
   case currentTemperature = 2
   case targetTemperature = 3
   case temperatureUnit = 4
   case liquidLevel = 5
   case dateTimeAndZone = 6
   case battery = 7
   case liquidState = 8
   case volume = 9
   case lastLocation = 10
   case acceleration = 11
   case firmware = 12
   case mugId = 13
   case dsk = 14
   case udsk = 15
   case controlRegisterAddress = 16
   case controlRegisterData = 17
   case pushEvent = 18
   case statistics = 19
   case ledColor = 20
}

/// Bluetooth Low Energy service UUIDs, characteristic UUIDs, and manufacturer IDs used by Ember mugs.
public enum EmberUuids {
   public static let emberCompanyId: UInt16 = 0x03C1
   public static let testingCompanyId: UInt16 = 0xFFFF

   public static let standardService = "fc543622-236c-4c94-8fa9-944a3e5353fa"
   public static let travelMugService = "fc543621-236c-4c94-8fa9-944a3e5353fa"
   public static let travelMugServiceAlt = "fc5421a1-236c-4c94-8fa9-944a3e5353fa"

   public static let allServices: [String] = [
      standardService,
      travelMugService,
      travelMugServiceAlt
   ]

   public static let travelMugServices: [String] = [
      travelMugService,
      travelMugServiceAlt
   ]

   public static let mugName = forCharacteristic(.mugName)
   public static let currentTemperature = forCharacteristic(.currentTemperature)
   public static let targetTemperature = forCharacteristic(.targetTemperature)
   public static let temperatureUnit = forCharacteristic(.temperatureUnit)
   public static let liquidLevel = forCharacteristic(.liquidLevel)
   public static let dateTimeAndZone = forCharacteristic(.dateTimeAndZone)
   public static let battery = forCharacteristic(.battery)
   public static let liquidState = forCharacteristic(.liquidState)
   public static let volume = forCharacteristic(.volume)
   public static let lastLocation = forCharacteristic(.lastLocation)
   public static let acceleration = forCharacteristic(.acceleration)
   public static let firmware = forCharacteristic(.firmware)
   public static let mugId = forCharacteristic(.mugId)
   public static let dsk = forCharacteristic(.dsk)
   public static let udsk = forCharacteristic(.udsk)
   public static let controlRegisterAddress = forCharacteristic(.controlRegisterAddress)
   public static let controlRegisterData = forCharacteristic(.controlRegisterData)
   public static let pushEvent = forCharacteristic(.pushEvent)
   public static let statistics = forCharacteristic(.statistics)
   public static let ledColor = forCharacteristic(.ledColor)

   private static let kindByUuid: [String: EmberCharacteristicKind] = {
      var map: [String: EmberCharacteristicKind] = [:]
      for kind in EmberCharacteristicKind.allCases {
         map[forCharacteristic(kind)] = kind
      }
      return map
   }()

   public static func forCharacteristic(_ kind: EmberCharacteristicKind) -> String {
      String(format: "fc54%04x-236c-4c94-8fa9-944a3e5353fa", kind.rawValue)
   }

   public static func isEmberService(_ uuid: String) -> Bool {
      let normalized = uuid.lowercased()
      return normalized == standardService || normalized == travelMugService || normalized == travelMugServiceAlt
   }

   public static func characteristicKind(for uuid: String) -> EmberCharacteristicKind? {
      kindByUuid[uuid.lowercased()]
   }

   /// Returns true for secret authentication characteristics (DSK and UDSK) whose raw payloads must never be logged or displayed.
   public static func isSensitive(_ uuid: String) -> Bool {
      guard let kind = characteristicKind(for: uuid) else { return false }
      return kind == .dsk || kind == .udsk
   }

   /// Returns true for characteristics carrying personal or device-identifying values redacted from share-safe exports.
   public static func isIdentifying(_ uuid: String) -> Bool {
      guard let kind = characteristicKind(for: uuid) else { return false }
      return kind == .mugName || kind == .mugId || kind == .lastLocation
   }

   public static func characteristicName(for uuid: String) -> String {
      switch characteristicKind(for: uuid) {
      case .mugName: return "Mug Name"
      case .currentTemperature: return "Current Temperature"
      case .targetTemperature: return "Target Temperature"
      case .temperatureUnit: return "Temperature Unit"
      case .liquidLevel: return "Liquid Level"
      case .dateTimeAndZone: return "Date, Time & Zone"
      case .battery: return "Battery"
      case .liquidState: return "Liquid State"
      case .volume: return "Volume Level"
      case .lastLocation: return "Last Location"
      case .acceleration: return "Acceleration"
      case .firmware: return "Firmware Info"
      case .mugId: return "Mug ID & Serial"
      case .dsk: return "DSK"
      case .udsk: return "UDSK"
      case .controlRegisterAddress: return "Control Register Address"
      case .controlRegisterData: return "Control Register Data"
      case .pushEvent: return "Push Event"
      case .statistics: return "Statistics"
      case .ledColor: return "LED Color"
      case nil: return uuid.lowercased()
      }
   }
}

public enum EmberTemperatureUnit: UInt8, CaseIterable, Sendable, Codable, Equatable {
   case celsius = 0
   case fahrenheit = 1

   public var symbol: String {
      self == .fahrenheit ? "°F" : "°C"
   }
}

public enum EmberLiquidState: UInt8, CaseIterable, Sendable, Codable, Equatable {
   case standby = 0
   case empty = 1
   case filling = 2
   case coldNoTempControl = 3
   case cooling = 4
   case heating = 5
   case targetTemperature = 6
   case warmNoTempControl = 7
   case unknown = 255
}

public enum EmberVolumeLevel: UInt8, CaseIterable, Sendable, Codable, Equatable {
   case low = 0
   case medium = 1
   case high = 2

   public var displayName: String {
      switch self {
      case .low: return "Low"
      case .medium: return "Medium"
      case .high: return "High"
      }
   }
}

public enum EmberPushEventKind: UInt8, CaseIterable, Sendable, Codable, Equatable {
   case unknown = 0
   case batteryChanged = 1
   case chargerConnected = 2
   case chargerDisconnected = 3
   case targetTemperatureChanged = 4
   case drinkTemperatureChanged = 5
   case authInfoNotFound = 6
   case liquidLevelChanged = 7
   case liquidStateChanged = 8
   case batteryVoltageStateChanged = 9
}

public enum EmberDeviceType: String, CaseIterable, Sendable, Codable, Equatable {
   case mug
   case travelMug
   case cup
   case tumbler
}

public enum EmberDeviceModel: String, CaseIterable, Sendable, Codable, Equatable {
   case unknown
   case cup6Oz
   case mug1TenOz
   case mug1FourteenOz
   case mug2TenOz
   case mug2FourteenOz
   case mug3TenOz
   case mug3FourteenOz
   case travelMug12Oz
   case tumbler16Oz
}

public enum EmberDeviceColour: String, CaseIterable, Sendable, Codable, Equatable {
   case unknown
   case black
   case white
   case red
   case copper
   case roseGold
   case stainlessSteel
   case gold
   case blue
   case grey
   case sageGreen
   case sandstone

   public var displayName: String {
      switch self {
      case .unknown: return "Unknown"
      case .black: return "Black"
      case .white: return "White"
      case .red: return "Red"
      case .copper: return "Copper"
      case .roseGold: return "Rose Gold"
      case .stainlessSteel: return "Stainless Steel"
      case .gold: return "Gold"
      case .blue: return "Blue"
      case .grey: return "Grey"
      case .sageGreen: return "Sage Green"
      case .sandstone: return "Sandstone"
      }
   }
}

public struct EmberModelInfo: Sendable, Codable, Equatable {
   public let model: EmberDeviceModel
   public let colour: EmberDeviceColour

   public static let unknown = EmberModelInfo(model: .unknown, colour: .unknown)

   public init(model: EmberDeviceModel, colour: EmberDeviceColour) {
      self.model = model
      self.colour = colour
   }

   public var displayName: String {
      switch model {
      case .cup6Oz: return "Ember Cup (6oz)"
      case .mug1TenOz: return "Ember Mug (10oz)"
      case .mug1FourteenOz: return "Ember Mug (14oz)"
      case .mug2TenOz: return "Ember Mug 2 (10oz)"
      case .mug2FourteenOz: return "Ember Mug 2 (14oz)"
      case .mug3TenOz: return "Ember Mug 3 (10oz)"
      case .mug3FourteenOz: return "Ember Mug 3 (14oz)"
      case .travelMug12Oz: return "Ember Travel Mug (12oz)"
      case .tumbler16Oz: return "Ember Tumbler (16oz)"
      case .unknown: return "Ember Device"
      }
   }

   public var modelCode: String {
      switch model {
      case .cup6Oz: return "CM21S"
      case .mug1TenOz: return "CM17"
      case .mug1FourteenOz: return "CM17P"
      case .mug2TenOz: return "CM19/CM21M"
      case .mug2FourteenOz: return "CM19P/CM21L"
      case .mug3TenOz: return "CM2510"
      case .mug3FourteenOz: return "CM2514"
      case .travelMug12Oz: return "TM19"
      case .tumbler16Oz: return "CM21XL"
      case .unknown: return "Unknown"
      }
   }

   public var capacityMl: Int? {
      switch model {
      case .cup6Oz: return 178
      case .mug1TenOz, .mug2TenOz, .mug3TenOz: return 295
      case .travelMug12Oz: return 355
      case .mug1FourteenOz, .mug2FourteenOz, .mug3FourteenOz: return 414
      case .tumbler16Oz: return 473
      case .unknown: return nil
      }
   }

   public var deviceType: EmberDeviceType {
      switch model {
      case .travelMug12Oz: return .travelMug
      case .tumbler16Oz: return .tumbler
      case .cup6Oz: return .cup
      default: return .mug
      }
   }

   public var supportsName: Bool {
      deviceType == .mug && model != .mug3TenOz && model != .mug3FourteenOz
   }

   public var supportsLedColor: Bool {
      deviceType != .travelMug
   }

   public var supportsVolumeLevel: Bool {
      deviceType == .travelMug
   }
}

public struct EmberBatteryInfo: Sendable, Codable, Equatable {
   public let percent: Int
   public let onChargingBase: Bool
   public let temperatureCelsius: Double?

   public init(percent: Int, onChargingBase: Bool, temperatureCelsius: Double?) {
      self.percent = percent
      self.onChargingBase = onChargingBase
      self.temperatureCelsius = temperatureCelsius
   }

   public static func fromBytes(_ data: Data) -> EmberBatteryInfo? {
      guard data.count >= 2 else { return nil }
      let bytes = [UInt8](data)
      let percent = min(max(Int(bytes[0]), 0), 100)
      let onChargingBase = bytes[1] == 1
      var temperatureCelsius: Double?
      if bytes.count >= 4 {
         let raw = UInt16(bytes[2]) | (UInt16(bytes[3]) << 8)
         if raw > 0 && raw < 10_000 {
            temperatureCelsius = (Double(raw) * 0.01 * 100.0).rounded() / 100.0
         }
      }
      return EmberBatteryInfo(percent: percent, onChargingBase: onChargingBase, temperatureCelsius: temperatureCelsius)
   }
}

public struct EmberFirmwareInfo: Sendable, Codable, Equatable {
   public let firmwareVersion: Int
   public let hardwareVersion: Int
   public let bootloaderVersion: Int

   public init(firmwareVersion: Int, hardwareVersion: Int, bootloaderVersion: Int) {
      self.firmwareVersion = firmwareVersion
      self.hardwareVersion = hardwareVersion
      self.bootloaderVersion = bootloaderVersion
   }

   public static func fromBytes(_ data: Data) -> EmberFirmwareInfo? {
      guard data.count >= 6 else { return nil }
      let bytes = [UInt8](data)
      let fw = Int(UInt16(bytes[0]) | (UInt16(bytes[1]) << 8))
      let hw = Int(UInt16(bytes[2]) | (UInt16(bytes[3]) << 8))
      let bl = Int(UInt16(bytes[4]) | (UInt16(bytes[5]) << 8))
      return EmberFirmwareInfo(firmwareVersion: fw, hardwareVersion: hw, bootloaderVersion: bl)
   }
}

public struct EmberMugMeta: Sendable, Codable, Equatable {
   public let mugId: String
   public let serialNumber: String

   public init(mugId: String, serialNumber: String) {
      self.mugId = mugId
      self.serialNumber = serialNumber
   }

   public static func fromBytes(_ data: Data) -> EmberMugMeta? {
      guard data.count >= 7 else { return nil }
      let bytes = [UInt8](data)
      let mugId = Data(bytes[0..<6]).base64EncodedString()
      let seventh = bytes[6]
      let isAlphanumeric = (seventh >= 48 && seventh <= 57)
         || (seventh >= 65 && seventh <= 90)
         || (seventh >= 97 && seventh <= 122)
      let serialStart = isAlphanumeric ? 6 : 7
      let serial: String
      if serialStart < bytes.count {
         let slice = Data(bytes[serialStart...])
         let decoded = String(decoding: slice, as: UTF8.self)
         serial = decoded.replacingOccurrences(of: "\0+$", with: "", options: .regularExpression)
      } else {
         serial = ""
      }
      return EmberMugMeta(mugId: mugId, serialNumber: serial)
   }
}

public struct EmberLedColor: Sendable, Codable, Equatable {
   public let red: UInt8
   public let green: UInt8
   public let blue: UInt8
   public let alpha: UInt8

   public static let white = EmberLedColor(red: 255, green: 255, blue: 255, alpha: 255)

   public init(red: UInt8, green: UInt8, blue: UInt8, alpha: UInt8 = 255) {
      self.red = red
      self.green = green
      self.blue = blue
      self.alpha = alpha
   }

   public var hex: String {
      String(format: "#%02X%02X%02X", red, green, blue)
   }

   public var rgbaHex: String {
      String(format: "#%02X%02X%02X%02X", red, green, blue, alpha)
   }

   public var bytes: Data {
      Data([red, green, blue, alpha])
   }

   public static func fromBytes(_ data: Data) -> EmberLedColor? {
      guard data.count >= 4 else { return nil }
      let bytes = [UInt8](data)
      return EmberLedColor(red: bytes[0], green: bytes[1], blue: bytes[2], alpha: bytes[3])
   }

   public static func parseHex(_ text: String?) -> EmberLedColor? {
      guard let text else { return nil }
      var trimmed = text.trimmingCharacters(in: .whitespacesAndNewlines)
      if trimmed.hasPrefix("#") {
         trimmed.removeFirst()
      }
      guard trimmed.count == 6 || trimmed.count == 8 else { return nil }
      let chars = Array(trimmed)
      guard
         let r = UInt8(String(chars[0...1]), radix: 16),
         let g = UInt8(String(chars[2...3]), radix: 16),
         let b = UInt8(String(chars[4...5]), radix: 16)
      else {
         return nil
      }
      let a: UInt8
      if chars.count == 8 {
         guard let parsedAlpha = UInt8(String(chars[6...7]), radix: 16) else { return nil }
         a = parsedAlpha
      } else {
         a = 255
      }
      return EmberLedColor(red: r, green: g, blue: b, alpha: a)
   }
}

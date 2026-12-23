// Copyright (c) 2026 James Maes (KofTwentyTwo)
// SPDX-License-Identifier: MIT

import Foundation

public enum ConnectionState: String, Sendable, Codable, Equatable {
   case disconnected
   case scanning
   case connecting
   case connected
   case reconnecting
}

public struct DiscoveredMug: Identifiable, Sendable, Codable, Equatable {
   public let id: String
   public let localName: String
   public let rssi: Int?
   public let isPaired: Bool
   public let modelInfo: EmberModelInfo
   public let serviceUuids: [String]
   public let manufacturerCompanyId: UInt16?
   public let manufacturerDataHex: String
   public let lastSeenUtc: Date

   public init(
      id: String,
      localName: String,
      rssi: Int?,
      isPaired: Bool,
      modelInfo: EmberModelInfo,
      serviceUuids: [String],
      manufacturerCompanyId: UInt16?,
      manufacturerDataHex: String,
      lastSeenUtc: Date
   ) {
      self.id = id
      self.localName = localName
      self.rssi = rssi
      self.isPaired = isPaired
      self.modelInfo = modelInfo
      self.serviceUuids = serviceUuids
      self.manufacturerCompanyId = manufacturerCompanyId
      self.manufacturerDataHex = manufacturerDataHex
      self.lastSeenUtc = lastSeenUtc
   }
}

public struct GattCharacteristicSnapshot: Identifiable, Sendable, Equatable {
   public var id: String { characteristicUuid }
   public let serviceUuid: String
   public let characteristicUuid: String
   public let name: String
   public let propertiesLabel: String
   public let rawBytes: Data
   public let hexValue: String
   public let decodedValue: String
   public let readError: String?
   public let updatedUtc: Date

   /// True when this characteristic holds sensitive authentication material (DSK/UDSK).
   public var isSensitive: Bool {
      EmberUuids.isSensitive(characteristicUuid)
   }

   /// Safe hex representation for UI and logs; always masks sensitive characteristics.
   public var displayHex: String {
      isSensitive ? "[REDACTED]" : hexValue
   }

   public init(
      serviceUuid: String,
      characteristicUuid: String,
      name: String,
      propertiesLabel: String,
      rawBytes: Data,
      hexValue: String,
      decodedValue: String,
      readError: String?,
      updatedUtc: Date
   ) {
      self.serviceUuid = serviceUuid
      self.characteristicUuid = characteristicUuid
      self.name = name
      self.propertiesLabel = propertiesLabel
      self.rawBytes = rawBytes
      self.hexValue = EmberUuids.isSensitive(characteristicUuid) ? "[REDACTED]" : hexValue
      self.decodedValue = decodedValue
      self.readError = readError
      self.updatedUtc = updatedUtc
   }
}

public struct MugCommandResult: Sendable, Equatable {
   public let succeeded: Bool
   public let errorMessage: String?
   public let confirmedTargetCelsius: Double?

   public init(succeeded: Bool, errorMessage: String? = nil, confirmedTargetCelsius: Double? = nil) {
      self.succeeded = succeeded
      self.errorMessage = errorMessage
      self.confirmedTargetCelsius = confirmedTargetCelsius
   }

   public static func success(confirmedTargetCelsius: Double? = nil) -> MugCommandResult {
      MugCommandResult(succeeded: true, errorMessage: nil, confirmedTargetCelsius: confirmedTargetCelsius)
   }

   public static func failure(_ message: String) -> MugCommandResult {
      MugCommandResult(succeeded: false, errorMessage: message, confirmedTargetCelsius: nil)
   }
}

public enum ProtocolEventKind: String, Sendable, Codable, Equatable {
   case discovery
   case connection
   case gattRead
   case gattWrite
   case pushEvent
   case error
}

public struct ProtocolEventEntry: Identifiable, Sendable, Equatable {
   public let id: UUID
   public let timestampUtc: Date
   public let kind: ProtocolEventKind
   public let message: String

   public init(
      id: UUID = UUID(),
      timestampUtc: Date = Date(),
      kind: ProtocolEventKind,
      message: String
   ) {
      self.id = id
      self.timestampUtc = timestampUtc
      self.kind = kind
      self.message = message
   }
}

public enum EmberTransportEvent: Sendable {
   case deviceDiscovered(DiscoveredMug)
   case characteristicNotified(uuid: String, payload: Data, timestampUtc: Date)
   case connectionLost(reason: String)
   case scanStopped(reason: String, isError: Bool)
   case bluetoothStateChanged(isAvailable: Bool, description: String)
}

public enum EmberTransportError: Error, LocalizedError, Sendable {
   case notConnected
   case deviceNotFound(String)
   case characteristicNotFound(String)
   case bluetoothUnavailable(String)
   case operationTimedOut(String)
   case unsupportedOperation(String)
   case operationFailed(String)

   public var errorDescription: String? {
      switch self {
      case .notConnected:
         return "Not connected to an Ember mug."
      case .deviceNotFound(let id):
         return "Ember mug \(id) not found."
      case .characteristicNotFound(let uuid):
         return "GATT characteristic \(uuid) not available on this mug."
      case .bluetoothUnavailable(let detail):
         return "Bluetooth unavailable: \(detail)"
      case .operationTimedOut(let detail):
         return "Bluetooth operation timed out: \(detail)"
      case .unsupportedOperation(let detail):
         return "Unsupported GATT operation: \(detail)"
      case .operationFailed(let detail):
         return detail
      }
   }
}

@MainActor
public protocol EmberBluetoothTransport: AnyObject {
   var isSimulated: Bool { get }
   var isScanning: Bool { get }
   var isConnected: Bool { get }
   var events: AsyncStream<EmberTransportEvent> { get }

   func knownDevices() async -> [DiscoveredMug]
   func startScanning() async throws
   func stopScanning() async
   func connect(deviceId: String) async throws
   func disconnect() async
   func readAllCharacteristics() async throws -> [GattCharacteristicSnapshot]
   func readCharacteristic(uuid: String) async throws -> Data?
   func writeCharacteristic(uuid: String, payload: Data) async throws
}

/// Deterministic in-memory Ember Mug 2 (14oz) simulator implementing `EmberBluetoothTransport`.
/// Used for offline inspection, demo mode, and automated tests without physical Bluetooth hardware.
@MainActor
public final class SimulatedEmberTransport: EmberBluetoothTransport {
   public static let defaultDeviceId = "E8:B4:C8:00:14:02"

   public let isSimulated = true
   public private(set) var isScanning = false
   public private(set) var isConnected = false
   public let events: AsyncStream<EmberTransportEvent>

   private let continuation: AsyncStream<EmberTransportEvent>.Continuation
   private let nowProvider: @Sendable () -> Date
   private var characteristics: [String: Data]

   public init(nowProvider: @escaping @Sendable () -> Date = { Date() }) {
      self.nowProvider = nowProvider
      var capturedContinuation: AsyncStream<EmberTransportEvent>.Continuation!
      self.events = AsyncStream { continuation in
         capturedContinuation = continuation
      }
      self.continuation = capturedContinuation
      self.characteristics = Self.createInitialCharacteristics(now: nowProvider())
   }

   deinit {
      continuation.finish()
   }

   public func knownDevices() async -> [DiscoveredMug] {
      [createDiscoveredMug()]
   }

   public func startScanning() async throws {
      isScanning = true
      continuation.yield(.deviceDiscovered(createDiscoveredMug()))
   }

   public func stopScanning() async {
      isScanning = false
   }

   public func connect(deviceId: String) async throws {
      guard deviceId == Self.defaultDeviceId else {
         throw EmberTransportError.deviceNotFound(deviceId)
      }
      isConnected = true
   }

   public func disconnect() async {
      isConnected = false
   }

   public func readAllCharacteristics() async throws -> [GattCharacteristicSnapshot] {
      guard isConnected else { throw EmberTransportError.notConnected }
      let now = nowProvider()
      let unit = characteristics[EmberUuids.temperatureUnit].flatMap(EmberProtocolCodec.decodeTemperatureUnit) ?? .celsius
      return characteristics.keys.sorted().map { uuid in
         let data = characteristics[uuid] ?? Data()
         return GattCharacteristicSnapshot(
            serviceUuid: EmberUuids.standardService,
            characteristicUuid: uuid,
            name: EmberUuids.characteristicName(for: uuid),
            propertiesLabel: Self.propertiesLabel(for: uuid),
            rawBytes: data,
            hexValue: EmberProtocolCodec.formatHex(data),
            decodedValue: EmberProtocolCodec.describeCharacteristicValue(uuid: uuid, data: data, unit: unit),
            readError: nil,
            updatedUtc: now
         )
      }
   }

   public func readCharacteristic(uuid: String) async throws -> Data? {
      guard isConnected else { throw EmberTransportError.notConnected }
      return characteristics[uuid.lowercased()]
   }

   public func writeCharacteristic(uuid: String, payload: Data) async throws {
      guard isConnected else { throw EmberTransportError.notConnected }
      let key = uuid.lowercased()
      characteristics[key] = payload
      if key == EmberUuids.targetTemperature {
         updateSimulatedLiquidState()
         emitPushEvent(.targetTemperatureChanged)
         emitPushEvent(.liquidStateChanged)
      }
   }

   public func simulateThermalStep(deltaCelsius: Double = 0.5) {
      guard isConnected else { return }
      var current = characteristics[EmberUuids.currentTemperature].flatMap(EmberProtocolCodec.decodeTemperatureCelsius) ?? 55.0
      let target = characteristics[EmberUuids.targetTemperature].flatMap(EmberProtocolCodec.decodeTemperatureCelsius) ?? 55.0
      if target == 0 {
         current = max(22.0, current - abs(deltaCelsius))
      } else if current < target {
         current = min(target, current + abs(deltaCelsius))
      } else if current > target {
         current = max(target, current - abs(deltaCelsius))
      }
      let raw = UInt16((current * 100.0).rounded(.toNearestOrAwayFromZero))
      characteristics[EmberUuids.currentTemperature] = Data([UInt8(raw & 0xFF), UInt8((raw >> 8) & 0xFF)])
      updateSimulatedLiquidState()
      emitPushEvent(.drinkTemperatureChanged)
      emitPushEvent(.liquidStateChanged)
   }

   public func simulateBatteryLevel(_ percent: Int, onChargingBase: Bool, batteryTempCelsius: Double? = 37.1) {
      var bytes: [UInt8] = [UInt8(min(max(percent, 0), 100)), onChargingBase ? 1 : 0]
      if let temp = batteryTempCelsius {
         let raw = UInt16((temp * 100.0).rounded(.toNearestOrAwayFromZero))
         bytes.append(UInt8(raw & 0xFF))
         bytes.append(UInt8((raw >> 8) & 0xFF))
      }
      characteristics[EmberUuids.battery] = Data(bytes)
      emitPushEvent(.batteryChanged)
   }

   public func simulateConnectionDrop(reason: String = "Simulated link loss") {
      guard isConnected else { return }
      isConnected = false
      continuation.yield(.connectionLost(reason: reason))
   }

   private func createDiscoveredMug() -> DiscoveredMug {
      let mfg = Data([0x01, 0x02, 0x02, 0x01])
      return DiscoveredMug(
         id: Self.defaultDeviceId,
         localName: "Ember Ceramic Mug",
         rssi: -54,
         isPaired: true,
         modelInfo: EmberProtocolCodec.decodeModelInfo(
            companyId: EmberUuids.emberCompanyId,
            manufacturerData: mfg,
            serviceUuids: [EmberUuids.standardService],
            localName: "Ember Ceramic Mug"
         ),
         serviceUuids: [EmberUuids.standardService],
         manufacturerCompanyId: EmberUuids.emberCompanyId,
         manufacturerDataHex: EmberProtocolCodec.formatHex(mfg),
         lastSeenUtc: nowProvider()
      )
   }

   private func updateSimulatedLiquidState() {
      let current = characteristics[EmberUuids.currentTemperature].flatMap(EmberProtocolCodec.decodeTemperatureCelsius) ?? 55.0
      let target = characteristics[EmberUuids.targetTemperature].flatMap(EmberProtocolCodec.decodeTemperatureCelsius) ?? 55.0
      let state: EmberLiquidState
      if target == 0 {
         state = .warmNoTempControl
      } else if abs(current - target) <= 0.25 {
         state = .targetTemperature
      } else {
         state = current < target ? .heating : .cooling
      }
      characteristics[EmberUuids.liquidState] = Data([state.rawValue])
   }

   private func emitPushEvent(_ kind: EmberPushEventKind) {
      let payload = Data([kind.rawValue])
      characteristics[EmberUuids.pushEvent] = payload
      continuation.yield(.characteristicNotified(uuid: EmberUuids.pushEvent, payload: payload, timestampUtc: nowProvider()))
   }

   private static func createInitialCharacteristics(now: Date) -> [String: Data] {
      let currentTemp = Data([0x12, 0x16]) // 56.50 C
      let targetTemp = Data([0x76, 0x16])  // 57.50 C
      let battery = Data([86, 1, 0x7E, 0x0E]) // 86%, charging, 37.10 C
      let firmware = Data([0x7C, 0x01, 0x0E, 0x00, 0x15, 0x00]) // 380 / 14 / 21
      var mugId = Data([0x11, 0x22, 0x33, 0x44, 0x55, 0x66, 0x2D])
      mugId.append(Data("CM19P-SIM0001".utf8))
      let udsk = (try? EmberProtocolCodec.encodeUdsk("SIMULATED-UDSK")) ?? Data()

      return [
         EmberUuids.mugName: Data("Desk Mug".utf8),
         EmberUuids.currentTemperature: currentTemp,
         EmberUuids.targetTemperature: targetTemp,
         EmberUuids.temperatureUnit: Data([EmberTemperatureUnit.fahrenheit.rawValue]),
         EmberUuids.liquidLevel: Data([24]),
         EmberUuids.dateTimeAndZone: EmberProtocolCodec.encodeDateTimeZone(now),
         EmberUuids.battery: battery,
         EmberUuids.liquidState: Data([EmberLiquidState.heating.rawValue]),
         EmberUuids.firmware: firmware,
         EmberUuids.mugId: mugId,
         EmberUuids.dsk: Data([0x44, 0x53, 0x4B, 0x2D, 0x53, 0x49, 0x4D, 0x30]),
         EmberUuids.udsk: udsk,
         EmberUuids.pushEvent: Data([EmberPushEventKind.drinkTemperatureChanged.rawValue]),
         EmberUuids.ledColor: Data([0xE0, 0x5A, 0x1E, 0xFF])
      ]
   }

   private static func propertiesLabel(for uuid: String) -> String {
      switch EmberUuids.characteristicKind(for: uuid) {
      case .mugName, .targetTemperature, .temperatureUnit, .dateTimeAndZone, .udsk, .ledColor:
         return "Read, Write"
      case .pushEvent:
         return "Read, Notify"
      default:
         return "Read"
      }
   }
}

// Copyright (c) 2026 James Maes (KofTwentyTwo)
// SPDX-License-Identifier: MIT

import Foundation
#if canImport(CoreBluetooth)
@preconcurrency import CoreBluetooth

/// Real Apple CoreBluetooth implementation of `EmberBluetoothTransport` for macOS and iOS/iPadOS.
/// Eliminates retain cycles and force-unwraps; exposes all Ember services and GATT characteristics safely.
@MainActor
public final class CoreBluetoothEmberTransport: NSObject, EmberBluetoothTransport {
   public let isSimulated = false
   public private(set) var isScanning = false
   public private(set) var isConnected = false
   public let events: AsyncStream<EmberTransportEvent>

   private let continuation: AsyncStream<EmberTransportEvent>.Continuation
   private var centralManager: CBCentralManager?
   private var peripheralsById: [String: CBPeripheral] = [:]
   private var discoveredById: [String: DiscoveredMug] = [:]
   private var activePeripheral: CBPeripheral?
   private var characteristicsByUuid: [String: CBCharacteristic] = [:]
   private var serviceUuidByCharUuid: [String: String] = [:]

   private var connectContinuation: CheckedContinuation<Void, Error>?
   private var discoveryContinuation: CheckedContinuation<Void, Error>?
   private var pendingReads: [String: CheckedContinuation<Data?, Error>] = [:]
   private var pendingWrites: [String: CheckedContinuation<Void, Error>] = [:]

   public override init() {
      var capturedContinuation: AsyncStream<EmberTransportEvent>.Continuation!
      self.events = AsyncStream { continuation in
         capturedContinuation = continuation
      }
      self.continuation = capturedContinuation
      super.init()
   }

   deinit {
      continuation.finish()
   }

   private func ensureCentralManager() -> CBCentralManager {
      if let centralManager {
         return centralManager
      }
      let manager = CBCentralManager(delegate: self, queue: .main)
      self.centralManager = manager
      return manager
   }

   public func knownDevices() async -> [DiscoveredMug] {
      let manager = ensureCentralManager()
      guard manager.state == .poweredOn else {
         return Array(discoveredById.values)
      }
      let serviceCbuuids = EmberUuids.allServices.map { CBUUID(string: $0) }
      let connected = manager.retrieveConnectedPeripherals(withServices: serviceCbuuids)
      for peripheral in connected {
         let id = peripheral.identifier.uuidString
         peripheralsById[id] = peripheral
         if discoveredById[id] == nil {
            let name = peripheral.name ?? "Ember Mug"
            discoveredById[id] = DiscoveredMug(
               id: id,
               localName: name,
               rssi: nil,
               isPaired: true,
               modelInfo: EmberProtocolCodec.decodeModelInfo(
                  companyId: nil,
                  manufacturerData: Data(),
                  serviceUuids: EmberUuids.allServices,
                  localName: name
               ),
               serviceUuids: EmberUuids.allServices,
               manufacturerCompanyId: nil,
               manufacturerDataHex: "",
               lastSeenUtc: Date()
            )
         }
      }
      return Array(discoveredById.values)
   }

   public func startScanning() async throws {
      let manager = ensureCentralManager()
      guard manager.state == .poweredOn else {
         let description = Self.describeState(manager.state)
         throw EmberTransportError.bluetoothUnavailable(description)
      }
      let services = EmberUuids.allServices.map { CBUUID(string: $0) }
      manager.scanForPeripherals(withServices: services, options: [CBCentralManagerScanOptionAllowDuplicatesKey: false])
      isScanning = true
   }

   public func stopScanning() async {
      centralManager?.stopScan()
      isScanning = false
   }

   public func connect(deviceId: String) async throws {
      let manager = ensureCentralManager()
      guard manager.state == .poweredOn else {
         throw EmberTransportError.bluetoothUnavailable(Self.describeState(manager.state))
      }

      var peripheral = peripheralsById[deviceId]
      if peripheral == nil, let uuid = UUID(uuidString: deviceId) {
         peripheral = manager.retrievePeripherals(withIdentifiers: [uuid]).first
         if let peripheral {
            peripheralsById[deviceId] = peripheral
         }
      }

      guard let target = peripheral else {
         throw EmberTransportError.deviceNotFound(deviceId)
      }

      if isScanning {
         manager.stopScan()
         isScanning = false
      }

      characteristicsByUuid.removeAll()
      serviceUuidByCharUuid.removeAll()
      target.delegate = self

      try await withCheckedThrowingContinuation { (cont: CheckedContinuation<Void, Error>) in
         self.connectContinuation = cont
         manager.connect(target, options: nil)
      }

      activePeripheral = target
      isConnected = true

      let emberServices = EmberUuids.allServices.map { CBUUID(string: $0) }
      try await withCheckedThrowingContinuation { (cont: CheckedContinuation<Void, Error>) in
         self.discoveryContinuation = cont
         target.discoverServices(emberServices)
      }

      if let pushChar = characteristicsByUuid[EmberUuids.pushEvent] {
         target.setNotifyValue(true, for: pushChar)
      }
   }

   public func disconnect() async {
      if let peripheral = activePeripheral {
         centralManager?.cancelPeripheralConnection(peripheral)
      }
      activePeripheral = nil
      isConnected = false
      characteristicsByUuid.removeAll()
      serviceUuidByCharUuid.removeAll()
      failPendingOperations(with: EmberTransportError.notConnected)
   }

   public func readAllCharacteristics() async throws -> [GattCharacteristicSnapshot] {
      guard isConnected, activePeripheral != nil else {
         throw EmberTransportError.notConnected
      }

      let now = Date()
      let orderedUuids = characteristicsByUuid.keys.sorted()
      var rawByUuid: [String: Data] = [:]
      var errorByUuid: [String: String] = [:]

      for uuid in orderedUuids {
         guard let char = characteristicsByUuid[uuid], char.properties.contains(.read) else {
            continue
         }
         do {
            if let data = try await readCharacteristic(uuid: uuid) {
               rawByUuid[uuid] = data
            }
         } catch {
            errorByUuid[uuid] = error.localizedDescription
         }
      }

      let unit = rawByUuid[EmberUuids.temperatureUnit].flatMap(EmberProtocolCodec.decodeTemperatureUnit) ?? .celsius
      return orderedUuids.map { uuid in
         let char = characteristicsByUuid[uuid]
         let data = rawByUuid[uuid] ?? Data()
         return GattCharacteristicSnapshot(
            serviceUuid: serviceUuidByCharUuid[uuid] ?? EmberUuids.standardService,
            characteristicUuid: uuid,
            name: EmberUuids.characteristicName(for: uuid),
            propertiesLabel: char.map(Self.formatProperties) ?? "",
            rawBytes: data,
            hexValue: EmberProtocolCodec.formatHex(data),
            decodedValue: EmberProtocolCodec.describeCharacteristicValue(uuid: uuid, data: data, unit: unit),
            readError: errorByUuid[uuid],
            updatedUtc: now
         )
      }
   }

   public func readCharacteristic(uuid: String) async throws -> Data? {
      guard isConnected, let peripheral = activePeripheral else {
         throw EmberTransportError.notConnected
      }
      let key = uuid.lowercased()
      guard let characteristic = characteristicsByUuid[key] else {
         return nil
      }
      return try await withCheckedThrowingContinuation { cont in
         pendingReads[key] = cont
         peripheral.readValue(for: characteristic)
      }
   }

   public func writeCharacteristic(uuid: String, payload: Data) async throws {
      guard isConnected, let peripheral = activePeripheral else {
         throw EmberTransportError.notConnected
      }
      let key = uuid.lowercased()
      guard let characteristic = characteristicsByUuid[key] else {
         throw EmberTransportError.characteristicNotFound(uuid)
      }
      let writeType: CBCharacteristicWriteType = characteristic.properties.contains(.write) ? .withResponse : .withoutResponse
      if writeType == .withoutResponse {
         peripheral.writeValue(payload, for: characteristic, type: .withoutResponse)
         return
      }
      try await withCheckedThrowingContinuation { cont in
         pendingWrites[key] = cont
         peripheral.writeValue(payload, for: characteristic, type: .withResponse)
      }
   }

   private func failPendingOperations(with error: Error) {
      connectContinuation?.resume(throwing: error)
      connectContinuation = nil
      discoveryContinuation?.resume(throwing: error)
      discoveryContinuation = nil
      let reads = pendingReads
      pendingReads.removeAll()
      for (_, cont) in reads {
         cont.resume(throwing: error)
      }
      let writes = pendingWrites
      pendingWrites.removeAll()
      for (_, cont) in writes {
         cont.resume(throwing: error)
      }
   }

   private static func describeState(_ state: CBManagerState) -> String {
      switch state {
      case .poweredOn: return "Bluetooth is powered on."
      case .poweredOff: return "Bluetooth is turned off."
      case .unauthorized: return "Bluetooth permission was denied."
      case .unsupported: return "Bluetooth Low Energy is not supported on this device."
      case .resetting: return "Bluetooth is resetting."
      case .unknown: return "Bluetooth is initializing."
      @unknown default: return "Bluetooth state unavailable."
      }
   }

   private static func formatProperties(_ characteristic: CBCharacteristic) -> String {
      var labels: [String] = []
      if characteristic.properties.contains(.read) { labels.append("Read") }
      if characteristic.properties.contains(.write) || characteristic.properties.contains(.writeWithoutResponse) {
         labels.append("Write")
      }
      if characteristic.properties.contains(.notify) { labels.append("Notify") }
      if characteristic.properties.contains(.indicate) { labels.append("Indicate") }
      return labels.joined(separator: ", ")
   }
}

extension CoreBluetoothEmberTransport: @preconcurrency CBCentralManagerDelegate {
   public func centralManagerDidUpdateState(_ central: CBCentralManager) {
      let available = central.state == .poweredOn
      let description = Self.describeState(central.state)
      continuation.yield(.bluetoothStateChanged(isAvailable: available, description: description))
      if !available && isScanning {
         isScanning = false
         continuation.yield(.scanStopped(reason: description, isError: true))
      }
   }

   public func centralManager(
      _ central: CBCentralManager,
      didDiscover peripheral: CBPeripheral,
      advertisementData: [String: Any],
      rssi RSSI: NSNumber
   ) {
      let id = peripheral.identifier.uuidString
      peripheralsById[id] = peripheral

      let advertisedServices = (advertisementData[CBAdvertisementDataServiceUUIDsKey] as? [CBUUID] ?? [])
         .map { $0.uuidString.lowercased() }
      let localName = (advertisementData[CBAdvertisementDataLocalNameKey] as? String)
         ?? peripheral.name
         ?? "Ember Mug"

      var companyId: UInt16?
      var manufacturerPayload = Data()
      if let rawMfg = advertisementData[CBAdvertisementDataManufacturerDataKey] as? Data, rawMfg.count >= 2 {
         let bytes = [UInt8](rawMfg)
         companyId = UInt16(bytes[0]) | (UInt16(bytes[1]) << 8)
         if rawMfg.count > 2 {
            manufacturerPayload = Data(bytes[2...])
         }
      }

      let modelInfo = EmberProtocolCodec.decodeModelInfo(
         companyId: companyId,
         manufacturerData: manufacturerPayload,
         serviceUuids: advertisedServices,
         localName: localName
      )

      let mug = DiscoveredMug(
         id: id,
         localName: localName,
         rssi: RSSI.intValue,
         isPaired: false,
         modelInfo: modelInfo,
         serviceUuids: advertisedServices,
         manufacturerCompanyId: companyId,
         manufacturerDataHex: EmberProtocolCodec.formatHex(manufacturerPayload),
         lastSeenUtc: Date()
      )
      discoveredById[id] = mug
      continuation.yield(.deviceDiscovered(mug))
   }

   public func centralManager(_ central: CBCentralManager, didConnect peripheral: CBPeripheral) {
      connectContinuation?.resume()
      connectContinuation = nil
   }

   public func centralManager(_ central: CBCentralManager, didFailToConnect peripheral: CBPeripheral, error: Error?) {
      let err = error ?? EmberTransportError.operationFailed("Connection failed.")
      connectContinuation?.resume(throwing: err)
      connectContinuation = nil
   }

   public func centralManager(_ central: CBCentralManager, didDisconnectPeripheral peripheral: CBPeripheral, error: Error?) {
      let wasConnected = isConnected
      isConnected = false
      activePeripheral = nil
      characteristicsByUuid.removeAll()
      serviceUuidByCharUuid.removeAll()
      let reason = error?.localizedDescription ?? "Disconnected by peripheral."
      failPendingOperations(with: EmberTransportError.operationFailed(reason))
      if wasConnected {
         continuation.yield(.connectionLost(reason: reason))
      }
   }
}

extension CoreBluetoothEmberTransport: @preconcurrency CBPeripheralDelegate {
   public func peripheral(_ peripheral: CBPeripheral, didDiscoverServices error: Error?) {
      if let error {
         discoveryContinuation?.resume(throwing: error)
         discoveryContinuation = nil
         return
      }
      let emberServices = (peripheral.services ?? []).filter { EmberUuids.isEmberService($0.uuid.uuidString) }
      guard !emberServices.isEmpty else {
         discoveryContinuation?.resume(throwing: EmberTransportError.operationFailed("No Ember GATT service discovered."))
         discoveryContinuation = nil
         return
      }
      for service in emberServices {
         peripheral.discoverCharacteristics(nil, for: service)
      }
   }

   public func peripheral(_ peripheral: CBPeripheral, didDiscoverCharacteristicsFor service: CBService, error: Error?) {
      if let error {
         discoveryContinuation?.resume(throwing: error)
         discoveryContinuation = nil
         return
      }
      let serviceUuid = service.uuid.uuidString.lowercased()
      for characteristic in service.characteristics ?? [] {
         let uuid = characteristic.uuid.uuidString.lowercased()
         characteristicsByUuid[uuid] = characteristic
         serviceUuidByCharUuid[uuid] = serviceUuid
      }
      discoveryContinuation?.resume()
      discoveryContinuation = nil
   }

   public func peripheral(_ peripheral: CBPeripheral, didUpdateValueFor characteristic: CBCharacteristic, error: Error?) {
      let key = characteristic.uuid.uuidString.lowercased()
      if let cont = pendingReads.removeValue(forKey: key) {
         if let error {
            cont.resume(throwing: error)
         } else {
            cont.resume(returning: characteristic.value)
         }
         return
      }
      if error == nil, let data = characteristic.value {
         continuation.yield(.characteristicNotified(uuid: key, payload: data, timestampUtc: Date()))
      }
   }

   public func peripheral(_ peripheral: CBPeripheral, didWriteValueFor characteristic: CBCharacteristic, error: Error?) {
      let key = characteristic.uuid.uuidString.lowercased()
      if let cont = pendingWrites.removeValue(forKey: key) {
         if let error {
            cont.resume(throwing: error)
         } else {
            cont.resume()
         }
      }
   }
}
#endif

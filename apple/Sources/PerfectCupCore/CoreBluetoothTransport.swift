// Copyright (c) 2026 James Maes (KofTwentyTwo)
// SPDX-License-Identifier: MIT

import Foundation
#if canImport(CoreBluetooth)
@preconcurrency import CoreBluetooth

/// Real Apple CoreBluetooth implementation of `EmberBluetoothTransport` for macOS and iOS/iPadOS.
/// Enforces session-scoped delegate routing, serialized GATT operations, explicit timeouts,
/// multi-service discovery validation, and safe Bluetooth state transitions.
@MainActor
public final class CoreBluetoothEmberTransport: NSObject, EmberBluetoothTransport {
   public static let readinessTimeout: Duration = .seconds(4)
   public static let connectTimeout: Duration = .seconds(15)
   public static let discoveryTimeout: Duration = .seconds(10)
   public static let gattOperationTimeout: Duration = .seconds(8)
   public static let fallbackScanDelay: Duration = .seconds(3)

   public let isSimulated = false
   public private(set) var isScanning = false
   public private(set) var isConnected = false
   public let events: AsyncStream<EmberTransportEvent>

   private final class OneShotWaiter<Value: Sendable>: @unchecked Sendable {
      private let lock = NSLock()
      private var continuation: CheckedContinuation<Value, Error>?
      private var timeoutTask: Task<Void, Never>?

      init(_ continuation: CheckedContinuation<Value, Error>) {
         self.continuation = continuation
      }

      func setTimeoutTask(_ task: Task<Void, Never>) {
         lock.lock()
         if continuation == nil {
            lock.unlock()
            task.cancel()
            return
         }
         timeoutTask = task
         lock.unlock()
      }

      func resume(returning value: Value) {
         let cont: CheckedContinuation<Value, Error>?
         let timer: Task<Void, Never>?
         lock.lock()
         cont = continuation
         continuation = nil
         timer = timeoutTask
         timeoutTask = nil
         lock.unlock()
         timer?.cancel()
         cont?.resume(returning: value)
      }

      func resume(throwing error: Error) {
         let cont: CheckedContinuation<Value, Error>?
         let timer: Task<Void, Never>?
         lock.lock()
         cont = continuation
         continuation = nil
         timer = timeoutTask
         timeoutTask = nil
         lock.unlock()
         timer?.cancel()
         cont?.resume(throwing: error)
      }
   }

   private final class ConnectionSession {
      let generation: UInt64
      let deviceId: String
      let peripheral: CBPeripheral
      var isConnected = false
      var isInvalidated = false
      var discoveredServiceUuids: [String] = []
      var pendingCharacteristicServices: Set<String> = []
      var characteristicsByUuid: [String: CBCharacteristic] = [:]
      var serviceUuidByCharUuid: [String: String] = [:]
      var subscribedCharacteristicUuids: Set<String> = []

      var connectWaiter: OneShotWaiter<Void>?
      var discoveryWaiter: OneShotWaiter<Void>?
      var pendingReads: [String: [OneShotWaiter<Data?>]] = [:]
      var pendingWrites: [String: [OneShotWaiter<Void>]] = [:]
      var pendingNotify: [String: [OneShotWaiter<Void>]] = [:]

      init(generation: UInt64, deviceId: String, peripheral: CBPeripheral) {
         self.generation = generation
         self.deviceId = deviceId
         self.peripheral = peripheral
      }

      func failAllWaiters(with error: Error) {
         connectWaiter?.resume(throwing: error)
         connectWaiter = nil
         discoveryWaiter?.resume(throwing: error)
         discoveryWaiter = nil

         let reads = pendingReads
         pendingReads.removeAll()
         for (_, list) in reads {
            for waiter in list { waiter.resume(throwing: error) }
         }

         let writes = pendingWrites
         pendingWrites.removeAll()
         for (_, list) in writes {
            for waiter in list { waiter.resume(throwing: error) }
         }

         let notifies = pendingNotify
         pendingNotify.removeAll()
         for (_, list) in notifies {
            for waiter in list { waiter.resume(throwing: error) }
         }
      }
   }

   private let continuation: AsyncStream<EmberTransportEvent>.Continuation
   private var centralManager: CBCentralManager?
   private var peripheralsById: [String: CBPeripheral] = [:]
   private var discoveredById: [String: DiscoveredMug] = [:]
   private var sessionGeneration: UInt64 = 0
   private var activeSession: ConnectionSession?
   private var readinessWaiters: [OneShotWaiter<Void>] = []
   private var fallbackScanTask: Task<Void, Never>?
   private var gattTailTask: Task<Void, Never>?

   public override init() {
      var capturedContinuation: AsyncStream<EmberTransportEvent>.Continuation!
      self.events = AsyncStream { continuation in
         capturedContinuation = continuation
      }
      self.continuation = capturedContinuation
      super.init()
   }

   deinit {
      fallbackScanTask?.cancel()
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

   private func ensureBluetoothPoweredOn() async throws -> CBCentralManager {
      let manager = ensureCentralManager()
      switch manager.state {
      case .poweredOn:
         return manager
      case .unknown, .resetting:
         try await awaitWithTimeout(Self.readinessTimeout, label: "Bluetooth initialization") { waiter in
            self.readinessWaiters.append(waiter)
         } onCancel: { waiter in
            self.readinessWaiters.removeAll { $0 === waiter }
         }
         guard manager.state == .poweredOn else {
            throw EmberTransportError.bluetoothUnavailable(Self.describeState(manager.state))
         }
         return manager
      default:
         throw EmberTransportError.bluetoothUnavailable(Self.describeState(manager.state))
      }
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
            // Never pass EmberUuids.allServices into decodeModelInfo (that includes travelMugService
            // and misclassifies every ceramic mug as a Travel Mug). Keep model unknown until real
            // advertisement metadata or discovered GATT services confirm it.
            discoveredById[id] = DiscoveredMug(
               id: id,
               localName: name,
               rssi: nil,
               isPaired: true,
               modelInfo: EmberProtocolCodec.decodeModelInfo(
                  companyId: nil,
                  manufacturerData: Data(),
                  serviceUuids: [],
                  localName: name
               ),
               serviceUuids: [],
               manufacturerCompanyId: nil,
               manufacturerDataHex: "",
               lastSeenUtc: Date()
            )
         }
      }
      return Array(discoveredById.values)
   }

   public func startScanning() async throws {
      let manager = try await ensureBluetoothPoweredOn()
      fallbackScanTask?.cancel()
      let services = EmberUuids.allServices.map { CBUUID(string: $0) }
      manager.scanForPeripherals(withServices: services, options: [CBCentralManagerScanOptionAllowDuplicatesKey: false])
      isScanning = true

      // Bounded foreground fallback for Ember firmware variants that omit service UUIDs in scan packets
      // (filtered strictly to Ember company ID 0x03C1, testing ID 0xFFFF, or "Ember" local name prefix).
      let countAtStart = discoveredById.count
      fallbackScanTask = Task { [weak self] in
         do {
            try await Task.sleep(for: Self.fallbackScanDelay)
         } catch {
            return
         }
         guard let self, !Task.isCancelled, self.isScanning else { return }
         guard self.discoveredById.count == countAtStart, let activeManager = self.centralManager, activeManager.state == .poweredOn else {
            return
         }
         activeManager.stopScan()
         activeManager.scanForPeripherals(withServices: nil, options: [CBCentralManagerScanOptionAllowDuplicatesKey: false])
      }
   }

   public func stopScanning() async {
      fallbackScanTask?.cancel()
      fallbackScanTask = nil
      centralManager?.stopScan()
      isScanning = false
   }

   public func connect(deviceId: String) async throws {
      let manager = try await ensureBluetoothPoweredOn()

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
         await stopScanning()
      }

      invalidateActiveSession(cancelPeripheral: true, error: EmberTransportError.notConnected)

      sessionGeneration &+= 1
      let session = ConnectionSession(generation: sessionGeneration, deviceId: deviceId, peripheral: target)
      activeSession = session
      target.delegate = self

      do {
         try await awaitWithTimeout(Self.connectTimeout, label: "connect to \(deviceId)") { waiter in
            session.connectWaiter = waiter
            manager.connect(target, options: nil)
         } onCancel: { waiter in
            if session.connectWaiter === waiter {
               session.connectWaiter = nil
            }
            manager.cancelPeripheralConnection(target)
         }

         guard activeSession === session, !session.isInvalidated else {
            throw EmberTransportError.notConnected
         }

         session.isConnected = true
         isConnected = true

         let emberServices = EmberUuids.allServices.map { CBUUID(string: $0) }
         try await awaitWithTimeout(Self.discoveryTimeout, label: "GATT service discovery") { waiter in
            session.discoveryWaiter = waiter
            target.discoverServices(emberServices)
         } onCancel: { waiter in
            if session.discoveryWaiter === waiter {
               session.discoveryWaiter = nil
            }
         }

         guard activeSession === session, !session.isInvalidated else {
            throw EmberTransportError.notConnected
         }

         let hasTemperatureChar = session.characteristicsByUuid[EmberUuids.currentTemperature] != nil
            || session.characteristicsByUuid[EmberUuids.targetTemperature] != nil
         guard hasTemperatureChar else {
            throw EmberTransportError.operationFailed("Ember service discovered, but required temperature characteristics were missing.")
         }

         if let existing = discoveredById[deviceId], existing.serviceUuids.isEmpty, !session.discoveredServiceUuids.isEmpty {
            let updatedModel = EmberProtocolCodec.decodeModelInfo(
               companyId: existing.manufacturerCompanyId,
               manufacturerData: EmberProtocolCodec.parseHexBytes(existing.manufacturerDataHex) ?? Data(),
               serviceUuids: session.discoveredServiceUuids,
               localName: existing.localName
            )
            discoveredById[deviceId] = DiscoveredMug(
               id: existing.id,
               localName: existing.localName,
               rssi: existing.rssi,
               isPaired: true,
               modelInfo: updatedModel,
               serviceUuids: session.discoveredServiceUuids,
               manufacturerCompanyId: existing.manufacturerCompanyId,
               manufacturerDataHex: existing.manufacturerDataHex,
               lastSeenUtc: Date()
            )
         }

         if let pushChar = session.characteristicsByUuid[EmberUuids.pushEvent],
            pushChar.properties.contains(.notify) || pushChar.properties.contains(.indicate)
         {
            _ = try? await setNotifyValue(true, for: pushChar, in: session)
         }
      } catch {
         if activeSession === session {
            invalidateActiveSession(cancelPeripheral: true, error: error)
         } else {
            manager.cancelPeripheralConnection(target)
         }
         throw error
      }
   }

   public func disconnect() async {
      invalidateActiveSession(cancelPeripheral: true, error: EmberTransportError.notConnected)
   }

   public func readAllCharacteristics() async throws -> [GattCharacteristicSnapshot] {
      guard let session = activeSession, isConnected, !session.isInvalidated else {
         throw EmberTransportError.notConnected
      }

      let now = Date()
      let orderedUuids = session.characteristicsByUuid.keys.sorted()
      var rawByUuid: [String: Data] = [:]
      var errorByUuid: [String: String] = [:]

      for uuid in orderedUuids {
         guard activeSession === session, !session.isInvalidated else {
            throw EmberTransportError.notConnected
         }
         guard let char = session.characteristicsByUuid[uuid], char.properties.contains(.read) else {
            continue
         }
         // Push Event is notification-driven; skip polling it when subscribed so we don't clear/race notifications.
         if uuid == EmberUuids.pushEvent && session.subscribedCharacteristicUuids.contains(uuid) {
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
         let char = session.characteristicsByUuid[uuid]
         let data = rawByUuid[uuid] ?? Data()
         return GattCharacteristicSnapshot(
            serviceUuid: session.serviceUuidByCharUuid[uuid] ?? EmberUuids.standardService,
            characteristicUuid: uuid,
            name: EmberUuids.characteristicName(for: uuid),
            propertiesLabel: char.map(Self.formatProperties) ?? "",
            rawBytes: data,
            hexValue: EmberUuids.isSensitive(uuid) ? "[REDACTED]" : EmberProtocolCodec.formatHex(data),
            decodedValue: EmberProtocolCodec.describeCharacteristicValue(uuid: uuid, data: data, unit: unit),
            readError: errorByUuid[uuid],
            updatedUtc: now
         )
      }
   }

   public func readCharacteristic(uuid: String) async throws -> Data? {
      try await enqueueGattOperation {
         guard let session = self.activeSession, self.isConnected, !session.isInvalidated else {
            throw EmberTransportError.notConnected
         }
         let key = uuid.lowercased()
         guard let characteristic = session.characteristicsByUuid[key] else {
            return nil
         }
         guard characteristic.properties.contains(.read) else {
            throw EmberTransportError.unsupportedOperation("Characteristic \(EmberUuids.characteristicName(for: key)) is not readable.")
         }

         return try await self.awaitWithTimeout(Self.gattOperationTimeout, label: "read \(EmberUuids.characteristicName(for: key))") { waiter in
            let shouldIssueRead = (session.pendingReads[key]?.isEmpty ?? true)
            session.pendingReads[key, default: []].append(waiter)
            if shouldIssueRead {
               session.peripheral.readValue(for: characteristic)
            }
         } onCancel: { waiter in
            session.pendingReads[key]?.removeAll { $0 === waiter }
            if session.pendingReads[key]?.isEmpty == true {
               session.pendingReads.removeValue(forKey: key)
            }
         }
      }
   }

   public func writeCharacteristic(uuid: String, payload: Data) async throws {
      try await enqueueGattOperation {
         guard let session = self.activeSession, self.isConnected, !session.isInvalidated else {
            throw EmberTransportError.notConnected
         }
         let key = uuid.lowercased()
         guard let characteristic = session.characteristicsByUuid[key] else {
            throw EmberTransportError.characteristicNotFound(uuid)
         }

         let supportsWithResponse = characteristic.properties.contains(.write)
         let supportsWithoutResponse = characteristic.properties.contains(.writeWithoutResponse)
         guard supportsWithResponse || supportsWithoutResponse else {
            throw EmberTransportError.unsupportedOperation("Characteristic \(EmberUuids.characteristicName(for: key)) is not writable.")
         }

         if supportsWithResponse {
            try await self.awaitWithTimeout(Self.gattOperationTimeout, label: "write \(EmberUuids.characteristicName(for: key))") { waiter in
               session.pendingWrites[key, default: []].append(waiter)
               session.peripheral.writeValue(payload, for: characteristic, type: .withResponse)
            } onCancel: { waiter in
               session.pendingWrites[key]?.removeAll { $0 === waiter }
               if session.pendingWrites[key]?.isEmpty == true {
                  session.pendingWrites.removeValue(forKey: key)
               }
            }
         } else {
            session.peripheral.writeValue(payload, for: characteristic, type: .withoutResponse)
         }
      }
   }

   private func setNotifyValue(_ enabled: Bool, for characteristic: CBCharacteristic, in session: ConnectionSession) async throws {
      let key = characteristic.uuid.uuidString.lowercased()
      try await awaitWithTimeout(Self.gattOperationTimeout, label: "notify \(EmberUuids.characteristicName(for: key))") { waiter in
         session.pendingNotify[key, default: []].append(waiter)
         session.peripheral.setNotifyValue(enabled, for: characteristic)
      } onCancel: { waiter in
         session.pendingNotify[key]?.removeAll { $0 === waiter }
         if session.pendingNotify[key]?.isEmpty == true {
            session.pendingNotify.removeValue(forKey: key)
         }
      }
   }

   private func enqueueGattOperation<T: Sendable>(_ operation: @escaping @MainActor () async throws -> T) async throws -> T {
      let previous = gattTailTask
      let task = Task<T, Error> { @MainActor in
         if let previous {
            await previous.value
         }
         try Task.checkCancellation()
         return try await operation()
      }
      gattTailTask = Task<Void, Never> { @MainActor in
         _ = try? await task.value
      }
      return try await task.value
   }

   private func awaitWithTimeout<Value: Sendable>(
      _ duration: Duration,
      label: String,
      register: @MainActor (OneShotWaiter<Value>) -> Void,
      onCancel: @MainActor @escaping (OneShotWaiter<Value>) -> Void
   ) async throws -> Value {
      let waiterBox = WaiterRef<Value>()
      return try await withTaskCancellationHandler {
         try await withCheckedThrowingContinuation { (cont: CheckedContinuation<Value, Error>) in
            let waiter = OneShotWaiter(cont)
            waiterBox.set(waiter)
            let timer = Task { [weak self] in
               do {
                  try await Task.sleep(for: duration)
               } catch {
                  return
               }
               await MainActor.run {
                  guard self != nil else { return }
                  onCancel(waiter)
                  waiter.resume(throwing: EmberTransportError.operationTimedOut(label))
               }
            }
            waiter.setTimeoutTask(timer)
            register(waiter)
         }
      } onCancel: {
         Task { @MainActor in
            if let waiter = waiterBox.get() {
               onCancel(waiter)
               waiter.resume(throwing: CancellationError())
            }
         }
      }
   }

   private final class WaiterRef<Value: Sendable>: @unchecked Sendable {
      private let lock = NSLock()
      private var waiter: OneShotWaiter<Value>?

      func set(_ waiter: OneShotWaiter<Value>) {
         lock.lock()
         self.waiter = waiter
         lock.unlock()
      }

      func get() -> OneShotWaiter<Value>? {
         lock.lock()
         let value = waiter
         lock.unlock()
         return value
      }
   }

   private func invalidateActiveSession(cancelPeripheral: Bool, error: Error) {
      guard let session = activeSession else {
         isConnected = false
         return
      }
      session.isInvalidated = true
      session.isConnected = false
      activeSession = nil
      isConnected = false
      session.peripheral.delegate = nil
      if cancelPeripheral {
         centralManager?.cancelPeripheralConnection(session.peripheral)
      }
      session.failAllWaiters(with: error)
   }

   private func isCurrentSessionPeripheral(_ peripheral: CBPeripheral) -> ConnectionSession? {
      guard let session = activeSession, !session.isInvalidated,
            session.peripheral.identifier == peripheral.identifier
      else {
         return nil
      }
      return session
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

   private static func looksLikeEmberDevice(
      advertisedServices: [String],
      companyId: UInt16?,
      localName: String?
   ) -> Bool {
      if advertisedServices.contains(where: EmberUuids.isEmberService) {
         return true
      }
      if companyId == EmberUuids.emberCompanyId || companyId == EmberUuids.testingCompanyId {
         return true
      }
      if let name = localName?.trimmingCharacters(in: .whitespacesAndNewlines).lowercased(),
         name.hasPrefix("ember")
      {
         return true
      }
      return false
   }
}

extension CoreBluetoothEmberTransport: @preconcurrency CBCentralManagerDelegate {
   public func centralManagerDidUpdateState(_ central: CBCentralManager) {
      let available = central.state == .poweredOn
      let description = Self.describeState(central.state)
      continuation.yield(.bluetoothStateChanged(isAvailable: available, description: description))

      if available {
         let waiters = readinessWaiters
         readinessWaiters.removeAll()
         for waiter in waiters { waiter.resume(returning: ()) }
         return
      }

      if central.state != .unknown && central.state != .resetting {
         let err = EmberTransportError.bluetoothUnavailable(description)
         let waiters = readinessWaiters
         readinessWaiters.removeAll()
         for waiter in waiters { waiter.resume(throwing: err) }

         if isScanning {
            fallbackScanTask?.cancel()
            fallbackScanTask = nil
            isScanning = false
            continuation.yield(.scanStopped(reason: description, isError: true))
         }
         if activeSession != nil {
            let wasConnected = isConnected
            invalidateActiveSession(cancelPeripheral: false, error: err)
            if wasConnected {
               continuation.yield(.connectionLost(reason: description))
            }
         }
      }
   }

   public func centralManager(
      _ central: CBCentralManager,
      didDiscover peripheral: CBPeripheral,
      advertisementData: [String: Any],
      rssi RSSI: NSNumber
   ) {
      let advertisedServices = (advertisementData[CBAdvertisementDataServiceUUIDsKey] as? [CBUUID] ?? [])
         .map { $0.uuidString.lowercased() }
      let advertisedName = advertisementData[CBAdvertisementDataLocalNameKey] as? String
      let rawName = advertisedName ?? peripheral.name

      var companyId: UInt16?
      var manufacturerPayload = Data()
      if let rawMfg = advertisementData[CBAdvertisementDataManufacturerDataKey] as? Data, rawMfg.count >= 2 {
         let bytes = [UInt8](rawMfg)
         companyId = UInt16(bytes[0]) | (UInt16(bytes[1]) << 8)
         if rawMfg.count > 2 {
            manufacturerPayload = Data(bytes[2...])
         }
      }

      guard Self.looksLikeEmberDevice(
         advertisedServices: advertisedServices,
         companyId: companyId,
         localName: rawName
      ) else {
         return
      }

      let id = peripheral.identifier.uuidString
      peripheralsById[id] = peripheral
      let localName = rawName ?? "Ember Mug"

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
         isPaired: discoveredById[id]?.isPaired ?? false,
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
      guard let session = isCurrentSessionPeripheral(peripheral) else {
         central.cancelPeripheralConnection(peripheral)
         return
      }
      session.connectWaiter?.resume(returning: ())
      session.connectWaiter = nil
   }

   public func centralManager(_ central: CBCentralManager, didFailToConnect peripheral: CBPeripheral, error: Error?) {
      guard let session = isCurrentSessionPeripheral(peripheral) else { return }
      let err = error ?? EmberTransportError.operationFailed("Connection failed.")
      session.connectWaiter?.resume(throwing: err)
      session.connectWaiter = nil
   }

   public func centralManager(_ central: CBCentralManager, didDisconnectPeripheral peripheral: CBPeripheral, error: Error?) {
      guard let session = isCurrentSessionPeripheral(peripheral) else { return }
      let wasConnected = session.isConnected
      let reason = error?.localizedDescription ?? "Disconnected by peripheral."
      invalidateActiveSession(cancelPeripheral: false, error: EmberTransportError.operationFailed(reason))
      if wasConnected {
         continuation.yield(.connectionLost(reason: reason))
      }
   }
}

extension CoreBluetoothEmberTransport: @preconcurrency CBPeripheralDelegate {
   public func peripheral(_ peripheral: CBPeripheral, didDiscoverServices error: Error?) {
      guard let session = isCurrentSessionPeripheral(peripheral) else { return }
      if let error {
         session.discoveryWaiter?.resume(throwing: error)
         session.discoveryWaiter = nil
         return
      }
      let emberServices = (peripheral.services ?? []).filter { EmberUuids.isEmberService($0.uuid.uuidString) }
      guard !emberServices.isEmpty else {
         session.discoveryWaiter?.resume(throwing: EmberTransportError.operationFailed("No Ember GATT service discovered."))
         session.discoveryWaiter = nil
         return
      }
      session.discoveredServiceUuids = emberServices.map { $0.uuid.uuidString.lowercased() }
      session.pendingCharacteristicServices = Set(session.discoveredServiceUuids)
      for service in emberServices {
         peripheral.discoverCharacteristics(nil, for: service)
      }
   }

   public func peripheral(_ peripheral: CBPeripheral, didDiscoverCharacteristicsFor service: CBService, error: Error?) {
      guard let session = isCurrentSessionPeripheral(peripheral) else { return }
      if let error {
         session.discoveryWaiter?.resume(throwing: error)
         session.discoveryWaiter = nil
         return
      }
      let serviceUuid = service.uuid.uuidString.lowercased()
      for characteristic in service.characteristics ?? [] {
         let uuid = characteristic.uuid.uuidString.lowercased()
         session.characteristicsByUuid[uuid] = characteristic
         session.serviceUuidByCharUuid[uuid] = serviceUuid
      }
      session.pendingCharacteristicServices.remove(serviceUuid)
      if session.pendingCharacteristicServices.isEmpty {
         session.discoveryWaiter?.resume(returning: ())
         session.discoveryWaiter = nil
      }
   }

   public func peripheral(_ peripheral: CBPeripheral, didUpdateNotificationStateFor characteristic: CBCharacteristic, error: Error?) {
      guard let session = isCurrentSessionPeripheral(peripheral) else { return }
      let key = characteristic.uuid.uuidString.lowercased()
      if error == nil && characteristic.isNotifying {
         session.subscribedCharacteristicUuids.insert(key)
      } else {
         session.subscribedCharacteristicUuids.remove(key)
      }
      let waiters = session.pendingNotify.removeValue(forKey: key) ?? []
      for waiter in waiters {
         if let error {
            waiter.resume(throwing: error)
         } else {
            waiter.resume(returning: ())
         }
      }
   }

   public func peripheral(_ peripheral: CBPeripheral, didUpdateValueFor characteristic: CBCharacteristic, error: Error?) {
      guard let session = isCurrentSessionPeripheral(peripheral) else { return }
      let key = characteristic.uuid.uuidString.lowercased()
      if let waiters = session.pendingReads.removeValue(forKey: key), !waiters.isEmpty {
         for waiter in waiters {
            if let error {
               waiter.resume(throwing: error)
            } else {
               waiter.resume(returning: characteristic.value)
            }
         }
         return
      }
      if error == nil, let data = characteristic.value {
         continuation.yield(.characteristicNotified(uuid: key, payload: data, timestampUtc: Date()))
      }
   }

   public func peripheral(_ peripheral: CBPeripheral, didWriteValueFor characteristic: CBCharacteristic, error: Error?) {
      guard let session = isCurrentSessionPeripheral(peripheral) else { return }
      let key = characteristic.uuid.uuidString.lowercased()
      if var waiters = session.pendingWrites[key], !waiters.isEmpty {
         let waiter = waiters.removeFirst()
         if waiters.isEmpty {
            session.pendingWrites.removeValue(forKey: key)
         } else {
            session.pendingWrites[key] = waiters
         }
         if let error {
            waiter.resume(throwing: error)
         } else {
            waiter.resume(returning: ())
         }
      }
   }
}
#endif

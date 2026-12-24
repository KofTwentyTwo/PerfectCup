// Copyright (c) 2026 James Maes (KofTwentyTwo)
// SPDX-License-Identifier: MIT

import Foundation
import Observation

/// Central Swift 6 `@Observable` state machine coordinating Ember BLE discovery, connection lifecycle,
/// push events, controls, battery endurance tracking, alerts, and raw GATT inspection across macOS and iOS.
@MainActor
@Observable
public final class EmberMugController {
   public static let maxProtocolEvents = 250
   public static let maxHistorySamples = 360
   private static let maxAutoReconnectAttempts = 5

   public private(set) var connectionState: ConnectionState = .disconnected
   public private(set) var isSimulated: Bool
   public private(set) var isScanning = false
   public private(set) var isConnected = false
   public private(set) var connectionGeneration: UInt64 = 0
   public private(set) var discoveredMugs: [DiscoveredMug] = []
   public var selectedMugId: String?
   public private(set) var connectedDeviceId: String = ""
   public private(set) var connectedRssi: Int?
   public private(set) var modelInfo: EmberModelInfo = .unknown
   public private(set) var mugName: String = ""
   public private(set) var currentTempCelsius: Double?
   public private(set) var targetTempCelsius: Double?
   public private(set) var temperatureUnit: EmberTemperatureUnit = .fahrenheit
   public private(set) var liquidState: EmberLiquidState = .unknown
   public private(set) var liquidLevelRaw: Int?
   public private(set) var battery: EmberBatteryInfo?
   public private(set) var batteryVoltage: Int?
   public private(set) var ledColor: EmberLedColor = .white
   public private(set) var volumeLevel: EmberVolumeLevel?
   public private(set) var firmware: EmberFirmwareInfo?
   public private(set) var mugMeta: EmberMugMeta?
   public private(set) var mugDateTime: Date?
   public private(set) var hasUdsk = false
   public private(set) var lastSyncUtc: Date?
   public private(set) var lastRefreshSucceeded = false
   public private(set) var statusMessage = "Ready. Scan for nearby Ember mugs or connect the Demo Mug."
   public private(set) var gattCharacteristics: [GattCharacteristicSnapshot] = []
   public private(set) var protocolEvents: [ProtocolEventEntry] = []
   public private(set) var telemetryHistory: [MugTelemetrySample] = []
   public private(set) var lastWriteSucceeded = false
   public private(set) var lastWriteResult = MugCommandResult.success()
   public private(set) var batteryEndurance: BatteryEnduranceSummary
   public private(set) var batteryEnduranceTrials: [BatteryEnduranceTrial] = []
   public private(set) var guidedCalibrationState: GuidedCalibrationState = .idle
   public private(set) var guidedCalibrationMessage: String
   public private(set) var lastActiveTargetCelsius: Double = TemperaturePreset.defaultCelsius
   public var settings: AppSettings

   public var onAlert: (@MainActor (MugAlert) -> Void)?

   private final class ManagedTaskHolder: @unchecked Sendable {
      private let lock = NSLock()
      private var eventTask: Task<Void, Never>?
      private var pollTask: Task<Void, Never>?
      private var reconnectTask: Task<Void, Never>?

      func setEventTask(_ task: Task<Void, Never>?) {
         lock.lock()
         let previous = eventTask
         eventTask = task
         lock.unlock()
         previous?.cancel()
      }

      func setPollTask(_ task: Task<Void, Never>?) {
         lock.lock()
         let previous = pollTask
         pollTask = task
         lock.unlock()
         previous?.cancel()
      }

      func setReconnectTask(_ task: Task<Void, Never>?) {
         lock.lock()
         let previous = reconnectTask
         reconnectTask = task
         lock.unlock()
         previous?.cancel()
      }

      func cancelAll() {
         lock.lock()
         let e = eventTask
         let p = pollTask
         let r = reconnectTask
         eventTask = nil
         pollTask = nil
         reconnectTask = nil
         lock.unlock()
         e?.cancel()
         p?.cancel()
         r?.cancel()
      }
   }

   private var transport: any EmberBluetoothTransport
   private let settingsStore: AppSettingsStore
   private let enduranceTracker: BatteryEnduranceTracker
   private let alertEvaluator = MugAlertEvaluator()
   private let nowProvider: @Sendable () -> Date
   private let reconnectSleep: @Sendable (Duration) async throws -> Void
   private let persistAlertState: Bool
   private let tasks = ManagedTaskHolder()
   private var manualDisconnectRequested = false
   private var isBluetoothAvailable = true
   private var writeSequence: UInt64 = 0
   private var characteristicWriteSequences: [String: UInt64] = [:]

   public init(
      transport: any EmberBluetoothTransport,
      settingsStore: AppSettingsStore = AppSettingsStore(),
      enduranceStore: BatteryEnduranceStore = BatteryEnduranceStore(),
      nowProvider: @escaping @Sendable () -> Date = { Date() },
      persistAlertState: Bool = true,
      reconnectSleep: @escaping @Sendable (Duration) async throws -> Void = { try await Task.sleep(for: $0) }
   ) {
      self.transport = transport
      self.isSimulated = transport.isSimulated
      self.settingsStore = settingsStore
      self.settings = settingsStore.load()
      let tracker = BatteryEnduranceTracker(store: enduranceStore)
      self.enduranceTracker = tracker
      self.batteryEndurance = tracker.buildSummary(for: "")
      self.batteryEnduranceTrials = []
      self.guidedCalibrationState = tracker.guidedState
      self.guidedCalibrationMessage = tracker.guidedStatusMessage
      self.nowProvider = nowProvider
      self.persistAlertState = persistAlertState
      self.reconnectSleep = reconnectSleep
      attachEventLoop()
   }

   deinit {
      tasks.cancelAll()
   }

   /// Creates a session-bound optimistic target temperature coordinator backed by this controller.
   public func createTargetCoordinator(
      debounceDuration: Duration = TargetAdjustmentCoordinator.defaultDebounceDuration,
      sleepHandler: @escaping TargetAdjustmentCoordinator.SleepHandler = { try await Task.sleep(for: $0) }
   ) -> TargetAdjustmentCoordinator {
      let coordinator = TargetAdjustmentCoordinator(
         commitTarget: { [weak self] targetCelsius in
            guard let self else { return .failure("Controller deallocated.") }
            return await self.setTargetTemperatureWithResult(targetCelsius)
         },
         debounceDuration: debounceDuration,
         sleepHandler: sleepHandler
      )
      if isConnected && !connectedDeviceId.isEmpty {
         coordinator.resetForSession(
            deviceId: connectedDeviceId,
            generation: connectionGeneration,
            confirmedTargetCelsius: targetTempCelsius
         )
      }
      return coordinator
   }

   // MARK: - Derived Presentation Properties

   public var consistentMugName: String {
      let discovered = discoveredMugs.first { $0.id == connectedDeviceId }?.localName
      return MugDashboardState.consistentMugName(mugName: mugName, discoveredName: discovered, modelInfo: modelInfo)
   }

   public var currentTempDisplay: String {
      guard let currentTempCelsius else { return "--" }
      return EmberProtocolCodec.formatTemperature(currentTempCelsius, unit: temperatureUnit)
   }

   public var targetTempDisplay: String {
      guard let targetTempCelsius else { return "--" }
      if targetTempCelsius <= 0 { return "Heater Off" }
      return EmberProtocolCodec.formatTemperature(targetTempCelsius, unit: temperatureUnit)
   }

   public var liquidStateDisplay: String {
      EmberProtocolCodec.formatLiquidState(liquidState)
   }

   public var liquidLevelPercent: Int? {
      guard let liquidLevelRaw else { return nil }
      return EmberProtocolCodec.liquidLevelToPercent(liquidLevelRaw, deviceType: modelInfo.deviceType)
   }

   public var isHeaterOn: Bool {
      MugDashboardState.isHeaterOn(targetTempCelsius)
   }

   public var heaterStatusDisplay: String {
      MugDashboardState.formatHeaterStatus(targetTempCelsius: targetTempCelsius, liquidState: liquidState)
   }

   public var heaterActionLabel: String {
      MugDashboardState.formatHeaterActionLabel(targetTempCelsius)
   }

   public var liquidSummaryDisplay: String {
      MugDashboardState.formatLiquidSummary(percent: liquidLevelPercent, state: liquidState)
   }

   public var firmwareDisplay: String {
      guard let fw = firmware else { return "--" }
      return "FW \(fw.firmwareVersion) / HW \(fw.hardwareVersion) / BL \(fw.bootloaderVersion)"
   }

   public var batteryDisplay: String {
      guard let info = battery else { return "--" }
      let coaster = info.onChargingBase ? "On Coaster" : "On Battery"
      if let temp = info.temperatureCelsius {
         return "\(info.percent)% (\(coaster), \(EmberProtocolCodec.formatTemperature(temp, unit: temperatureUnit)))"
      }
      return "\(info.percent)% (\(coaster))"
   }

   public var trayStatus: TrayStatusInfo {
      TrayStatusFormatter.build(
         connectionState: connectionState,
         mugName: consistentMugName,
         currentTempCelsius: currentTempCelsius,
         targetTempCelsius: targetTempCelsius,
         unit: temperatureUnit,
         liquidState: liquidState,
         battery: battery
      )
   }

   /// Ordered, deduplicated list of connected, discovered, and previously saved mugs for quick switching.
   public var switchableDevices: [MugSwitchOption] {
      var options: [MugSwitchOption] = []
      var seen: Set<String> = []

      if isConnected && !connectedDeviceId.isEmpty {
         seen.insert(connectedDeviceId)
         let status = isSimulated ? "Demo · Monitoring" : "Monitoring"
         let detail = (liquidState != .empty && currentTempCelsius != nil)
            ? "\(status) · \(currentTempDisplay)"
            : status
         options.append(MugSwitchOption(
            id: connectedDeviceId,
            name: consistentMugName,
            detail: detail,
            isActive: true,
            isConnected: true,
            isSimulated: isSimulated
         ))
      }

      for mug in discoveredMugs where !mug.id.isEmpty && !seen.contains(mug.id) {
         seen.insert(mug.id)
         let remembered = settings.mugNames[mug.id]?.trimmingCharacters(in: .whitespacesAndNewlines)
         let name: String
         if let remembered, !remembered.isEmpty {
            name = remembered
         } else {
            name = MugDashboardState.consistentMugName(mugName: "", discoveredName: mug.localName, modelInfo: mug.modelInfo)
         }
         let modelLabel = mug.modelInfo.model != .unknown && name.caseInsensitiveCompare(mug.modelInfo.displayName) != .orderedSame
            ? mug.modelInfo.displayName
            : nil
         let detail: String
         if isSimulated {
            detail = modelLabel ?? "Demo"
         } else if let modelLabel {
            detail = "Nearby · \(modelLabel)"
         } else {
            detail = "Nearby"
         }
         options.append(MugSwitchOption(
            id: mug.id,
            name: name,
            detail: detail,
            isActive: false,
            isConnected: false,
            isSimulated: isSimulated
         ))
      }

      let savedEntries = settings.mugNames
         .filter { !$0.key.isEmpty && !seen.contains($0.key) }
         .sorted { lhs, rhs in
            if lhs.key == settings.lastDeviceId { return true }
            if rhs.key == settings.lastDeviceId { return false }
            return lhs.value.localizedCaseInsensitiveCompare(rhs.value) == .orderedAscending
         }

      for (deviceId, savedName) in savedEntries {
         seen.insert(deviceId)
         let trimmed = savedName.trimmingCharacters(in: .whitespacesAndNewlines)
         let name = trimmed.isEmpty ? deviceId : trimmed
         options.append(MugSwitchOption(
            id: deviceId,
            name: name,
            detail: "Saved",
            isActive: false,
            isConnected: false,
            isSimulated: false
         ))
      }

      var counts: [String: Int] = [:]
      for option in options {
         counts[option.name.lowercased(), default: 0] += 1
      }

      return options.map { option in
         guard (counts[option.name.lowercased()] ?? 0) > 1 else { return option }
         let suffix = String(option.id.suffix(4))
         return MugSwitchOption(
            id: option.id,
            name: "\(option.name) · \(suffix)",
            detail: option.detail,
            isActive: option.isActive,
            isConnected: option.isConnected,
            isSimulated: option.isSimulated
         )
      }
   }

   // MARK: - Lifecycle & Transport Management

   public func switchTransport(to newTransport: any EmberBluetoothTransport) async {
      await disconnect(clearRememberedDevice: false)
      tasks.setEventTask(nil)
      transport = newTransport
      isSimulated = newTransport.isSimulated
      discoveredMugs.removeAll()
      selectedMugId = nil
      attachEventLoop()
      statusMessage = isSimulated
         ? "Switched to Demo Mug (simulated Ember Mug 2)."
         : "Switched to Bluetooth Low Energy."
      addEvent(.connection, statusMessage)
      await loadKnownDevices()
   }

   public func connectDemoMug() async {
      let sim = SimulatedEmberTransport(nowProvider: nowProvider)
      await switchTransport(to: sim)
      await connect(deviceId: SimulatedEmberTransport.defaultDeviceId)
   }

   public func simulateDemoThermalStep() async {
      guard let sim = transport as? SimulatedEmberTransport else { return }
      sim.simulateThermalStep()
   }

   public func loadKnownDevices() async {
      let known = await transport.knownDevices()
      for mug in known {
         upsertDiscoveredMug(mug)
      }
   }

   public func startScan() async {
      do {
         await loadKnownDevices()
         try await transport.startScanning()
         isScanning = true
         if !isConnected {
            connectionState = .scanning
         }
         statusMessage = "Scanning for nearby Ember mugs..."
         addEvent(.discovery, "Started BLE advertisement scan.")
      } catch {
         isScanning = false
         if !isConnected {
            connectionState = .disconnected
         }
         statusMessage = error.localizedDescription
         addEvent(.error, "Scan failed: \(error.localizedDescription)")
      }
   }

   public func stopScan() async {
      await transport.stopScanning()
      isScanning = false
      if !isConnected {
         connectionState = .disconnected
      }
      statusMessage = "Bluetooth scan stopped."
      addEvent(.discovery, "Stopped BLE scan.")
   }

   public func connect(deviceId: String) async {
      tasks.setReconnectTask(nil)
      tasks.setPollTask(nil)
      manualDisconnectRequested = false
      do {
         if isScanning {
            await transport.stopScanning()
            isScanning = false
         }
         if !connectedDeviceId.isEmpty && connectedDeviceId != deviceId {
            resetTelemetry()
         }
         connectionGeneration &+= 1
         characteristicWriteSequences.removeAll()
         connectionState = .connecting
         statusMessage = "Connecting to \(deviceId)..."
         addEvent(.connection, statusMessage)

         try await transport.connect(deviceId: deviceId)
         connectedDeviceId = deviceId
         selectedMugId = deviceId
         if let known = discoveredMugs.first(where: { $0.id == deviceId }) {
            modelInfo = known.modelInfo
            connectedRssi = known.rssi
            if mugName.isEmpty {
               mugName = known.localName
            }
         }
         isConnected = true
         connectionState = .connected
         addEvent(.connection, "Connected to \(deviceId).")
         await refreshAllCharacteristics()

         if !isSimulated && isConnected {
            settings.lastDeviceId = deviceId
            settings.lastDeviceName = consistentMugName
            settings.mugNames[deviceId] = consistentMugName
            saveSettings()
         }
         syncEnduranceSnapshot()
         statusMessage = "Connected to \(consistentMugName)."
         startPolling()
      } catch {
         isConnected = false
         connectionState = .disconnected
         statusMessage = "Connection failed: \(error.localizedDescription)"
         addEvent(.error, statusMessage)
      }
   }

   public func disconnect(clearRememberedDevice: Bool = false) async {
      manualDisconnectRequested = true
      tasks.setReconnectTask(nil)
      tasks.setPollTask(nil)
      await transport.disconnect()
      enduranceTracker.handleDisconnect()
      connectionGeneration &+= 1
      characteristicWriteSequences.removeAll()
      resetTelemetry()
      connectionState = .disconnected
      isConnected = false
      if clearRememberedDevice && !isSimulated {
         settings.lastDeviceId = ""
         settings.lastDeviceName = ""
         saveSettings()
      }
      syncEnduranceSnapshot()
      statusMessage = "Disconnected."
      addEvent(.connection, "Disconnected from mug.")
   }

   // MARK: - Telemetry & Controls

   public func refreshAllCharacteristics() async {
      guard isConnected else {
         lastRefreshSucceeded = false
         return
      }
      let generationAtStart = connectionGeneration
      let sequenceAtStart = writeSequence
      do {
         let snapshots = try await transport.readAllCharacteristics()
         guard isConnected, generationAtStart == connectionGeneration else { return }
         gattCharacteristics = snapshots
         var sawBattery = false
         for snap in snapshots where snap.readError == nil && !snap.rawBytes.isEmpty {
            let key = snap.characteristicUuid.lowercased()
            if let lastWriteSeq = characteristicWriteSequences[key], lastWriteSeq > sequenceAtStart {
               continue
            }
            if EmberUuids.characteristicKind(for: key) == .battery {
               sawBattery = true
            }
            applyPayload(uuid: key, data: snap.rawBytes)
         }
         lastSyncUtc = nowProvider()
         lastRefreshSucceeded = true
         recordTelemetrySample(batteryUpdated: sawBattery)
         evaluateAlerts()
         addEvent(.gattRead, "Refreshed \(snapshots.count) GATT characteristics (\(currentTempDisplay) -> \(targetTempDisplay)).")
      } catch {
         lastRefreshSucceeded = false
         statusMessage = "Refresh failed: \(error.localizedDescription)"
         addEvent(.error, statusMessage)
      }
   }

   public func setTargetTemperatureCelsius(_ celsius: Double) async {
      _ = await setTargetTemperatureWithResult(celsius)
   }

   @discardableResult
   public func setTargetTemperatureWithResult(_ celsius: Double) async -> MugCommandResult {
      guard isConnected else {
         return recordCommandResult(.failure("Not connected to an Ember mug."))
      }
      do {
         let payload = try EmberProtocolCodec.encodeTargetTemperatureCelsius(celsius)
         try await transport.writeCharacteristic(uuid: EmberUuids.targetTemperature, payload: payload)
         markCharacteristicWrite(EmberUuids.targetTemperature)
         targetTempCelsius = celsius
         if celsius > 0 {
            lastActiveTargetCelsius = celsius
         }
         let display = celsius == 0 ? "Heater Off" : EmberProtocolCodec.formatTemperature(celsius, unit: temperatureUnit)
         statusMessage = "Target set to \(display)."
         addEvent(.gattWrite, "Wrote target temperature: \(display)")
         await refreshAllCharacteristics()
         return recordCommandResult(.success(confirmedTargetCelsius: targetTempCelsius ?? celsius))
      } catch {
         let msg = "Failed to set target temperature: \(error.localizedDescription)"
         statusMessage = msg
         addEvent(.error, msg)
         return recordCommandResult(.failure(msg))
      }
   }

   public func toggleHeater() async {
      _ = await toggleHeaterWithResult()
   }

   @discardableResult
   public func toggleHeaterWithResult() async -> MugCommandResult {
      await setTargetTemperatureWithResult(isHeaterOn ? 0.0 : lastActiveTargetCelsius)
   }

   public func applyPreset(_ preset: TemperaturePreset) async {
      _ = await setTargetTemperatureWithResult(preset.temperatureCelsius)
   }

   public func setTemperatureUnit(_ unit: EmberTemperatureUnit) async {
      _ = await setTemperatureUnitWithResult(unit)
   }

   @discardableResult
   public func setTemperatureUnitWithResult(_ unit: EmberTemperatureUnit) async -> MugCommandResult {
      guard isConnected else {
         temperatureUnit = unit
         return recordCommandResult(.success())
      }
      do {
         let payload = EmberProtocolCodec.encodeTemperatureUnit(unit)
         try await transport.writeCharacteristic(uuid: EmberUuids.temperatureUnit, payload: payload)
         markCharacteristicWrite(EmberUuids.temperatureUnit)
         temperatureUnit = unit
         statusMessage = "Display unit set to \(unit.symbol)."
         addEvent(.gattWrite, statusMessage)
         await refreshAllCharacteristics()
         return recordCommandResult(.success())
      } catch {
         let msg = "Failed to update unit: \(error.localizedDescription)"
         statusMessage = msg
         addEvent(.error, msg)
         return recordCommandResult(.failure(msg))
      }
   }

   public func setLedColor(_ color: EmberLedColor) async {
      _ = await setLedColorWithResult(color)
   }

   @discardableResult
   public func setLedColorWithResult(_ color: EmberLedColor) async -> MugCommandResult {
      guard isConnected else {
         return recordCommandResult(.failure("Not connected to an Ember mug."))
      }
      do {
         try await transport.writeCharacteristic(uuid: EmberUuids.ledColor, payload: color.bytes)
         markCharacteristicWrite(EmberUuids.ledColor)
         ledColor = color
         statusMessage = "LED colour updated to \(color.hex)."
         addEvent(.gattWrite, statusMessage)
         await refreshAllCharacteristics()
         return recordCommandResult(.success())
      } catch {
         let msg = "Failed to set LED colour: \(error.localizedDescription)"
         statusMessage = msg
         addEvent(.error, msg)
         return recordCommandResult(.failure(msg))
      }
   }

   public func setMugName(_ name: String) async {
      _ = await setMugNameWithResult(name)
   }

   @discardableResult
   public func setMugNameWithResult(_ name: String) async -> MugCommandResult {
      guard isConnected else {
         return recordCommandResult(.failure("Not connected to an Ember mug."))
      }
      do {
         let payload = try EmberProtocolCodec.encodeMugName(name)
         try await transport.writeCharacteristic(uuid: EmberUuids.mugName, payload: payload)
         markCharacteristicWrite(EmberUuids.mugName)
         mugName = name
         statusMessage = "Mug renamed to \(name)."
         addEvent(.gattWrite, statusMessage)
         await refreshAllCharacteristics()
         return recordCommandResult(.success())
      } catch {
         let msg = "Invalid mug name or write failed."
         statusMessage = msg
         addEvent(.error, msg)
         return recordCommandResult(.failure(msg))
      }
   }

   public func setVolumeLevel(_ level: EmberVolumeLevel) async {
      _ = await setVolumeLevelWithResult(level)
   }

   @discardableResult
   public func setVolumeLevelWithResult(_ level: EmberVolumeLevel) async -> MugCommandResult {
      guard isConnected else {
         return recordCommandResult(.failure("Not connected to an Ember mug."))
      }
      do {
         let payload = EmberProtocolCodec.encodeVolumeLevel(level)
         try await transport.writeCharacteristic(uuid: EmberUuids.volume, payload: payload)
         markCharacteristicWrite(EmberUuids.volume)
         volumeLevel = level
         statusMessage = "Travel mug volume set to \(level.displayName)."
         addEvent(.gattWrite, statusMessage)
         await refreshAllCharacteristics()
         return recordCommandResult(.success())
      } catch {
         let msg = "Failed to set volume: \(error.localizedDescription)"
         statusMessage = msg
         addEvent(.error, msg)
         return recordCommandResult(.failure(msg))
      }
   }

   /// Synchronizes the mug's internal clock and timezone offset to the host system clock.
   @discardableResult
   public func syncDateTime() async -> MugCommandResult {
      guard isConnected else {
         return recordCommandResult(.failure("Not connected to an Ember mug."))
      }
      do {
         let now = nowProvider()
         let payload = EmberProtocolCodec.encodeDateTimeZone(now)
         try await transport.writeCharacteristic(uuid: EmberUuids.dateTimeAndZone, payload: payload)
         markCharacteristicWrite(EmberUuids.dateTimeAndZone)
         mugDateTime = now
         statusMessage = "Synchronized mug date and time."
         addEvent(.gattWrite, statusMessage)
         await refreshAllCharacteristics()
         return recordCommandResult(.success())
      } catch {
         let msg = "Failed to synchronize mug clock: \(error.localizedDescription)"
         statusMessage = msg
         addEvent(.error, msg)
         return recordCommandResult(.failure(msg))
      }
   }

   /// Writes a generated or supplied UDSK authentication token to claim the mug without logging the secret.
   @discardableResult
   public func claimMugUdsk(_ token: String? = nil) async -> MugCommandResult {
      guard isConnected else {
         return recordCommandResult(.failure("Not connected to an Ember mug."))
      }
      let effectiveToken = token?.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty == false
         ? token!
         : UUID().uuidString.replacingOccurrences(of: "-", with: "").prefix(20).description
      do {
         let payload = try EmberProtocolCodec.encodeUdsk(effectiveToken)
         try await transport.writeCharacteristic(uuid: EmberUuids.udsk, payload: payload)
         markCharacteristicWrite(EmberUuids.udsk)
         hasUdsk = true
         statusMessage = "Claimed mug authentication (UDSK updated)."
         addEvent(.gattWrite, "Wrote UDSK ([REDACTED]).")
         await refreshAllCharacteristics()
         return recordCommandResult(.success())
      } catch {
         let msg = "Failed to claim mug UDSK: \(error.localizedDescription)"
         statusMessage = msg
         addEvent(.error, msg)
         return recordCommandResult(.failure(msg))
      }
   }

   public func readRawCharacteristic(uuid: String) async -> Data? {
      guard isConnected else { return nil }
      do {
         let data = try await transport.readCharacteristic(uuid: uuid)
         if let data, !data.isEmpty {
            applyPayload(uuid: uuid, data: data)
         }
         return data
      } catch {
         statusMessage = "Raw GATT read failed: \(error.localizedDescription)"
         addEvent(.error, statusMessage)
         return nil
      }
   }

   public func writeRawHex(uuid: String, hexText: String) async -> Bool {
      guard isConnected else { return false }
      guard let bytes = EmberProtocolCodec.parseHexBytes(hexText) else {
         statusMessage = "Invalid hex bytes. Use space-separated hex pairs (1–64 bytes)."
         return false
      }
      if let validationError = validateRawWrite(uuid: uuid, payload: bytes) {
         lastWriteSucceeded = false
         lastWriteResult = .failure(validationError)
         statusMessage = validationError
         addEvent(.error, validationError)
         return false
      }
      do {
         try await transport.writeCharacteristic(uuid: uuid, payload: bytes)
         markCharacteristicWrite(uuid)
         lastWriteSucceeded = true
         lastWriteResult = .success()
         let loggedPayload = EmberUuids.isSensitive(uuid) ? "[REDACTED]" : EmberProtocolCodec.formatHex(bytes)
         addEvent(.gattWrite, "Raw write to \(EmberUuids.characteristicName(for: uuid)): \(loggedPayload)")
         await refreshAllCharacteristics()
         return true
      } catch {
         lastWriteSucceeded = false
         lastWriteResult = .failure(error.localizedDescription)
         statusMessage = "Raw GATT write failed: \(error.localizedDescription)"
         addEvent(.error, statusMessage)
         return false
      }
   }

   public func startGuidedCalibration(targetTempCelsius: Double = BatteryEnduranceTracker.calibrationTargetCelsius) async -> Bool {
      guard isConnected && !connectedDeviceId.isEmpty else {
         statusMessage = "Connect to a mug before starting a guided battery calibration test."
         return false
      }
      let result = await setTargetTemperatureWithResult(targetTempCelsius)
      guard result.succeeded else { return false }
      enduranceTracker.startGuidedCalibration(
         mugKey: connectedDeviceId,
         mugName: consistentMugName,
         targetTempCelsius: targetTempCelsius
      )
      if let battery {
         enduranceTracker.observe(
            mugKey: connectedDeviceId,
            mugName: consistentMugName,
            timestampUtc: nowProvider(),
            currentTempCelsius: currentTempCelsius,
            targetTempCelsius: self.targetTempCelsius,
            liquidState: liquidState,
            battery: battery
         )
      }
      syncEnduranceSnapshot()
      statusMessage = enduranceTracker.guidedStatusMessage
      return true
   }

   public func cancelGuidedCalibration() {
      enduranceTracker.cancelGuidedCalibration()
      syncEnduranceSnapshot()
      statusMessage = enduranceTracker.guidedStatusMessage
   }

   public func resetBatteryEnduranceHistory() {
      guard !connectedDeviceId.isEmpty else { return }
      let saved = enduranceTracker.resetForMug(connectedDeviceId)
      syncEnduranceSnapshot()
      statusMessage = saved ? "Cleared saved battery endurance history." : "Could not save battery history changes."
   }

   @discardableResult
   public func saveSettings() -> Bool {
      settings.sanitize()
      let saved = settingsStore.save(settings)
      if !saved {
         statusMessage = "Could not save settings to disk."
         addEvent(.error, "Failed to persist settings.json.")
      }
      return saved
   }

   /// Exports a diagnostics snapshot. DSK and UDSK are ALWAYS redacted; personal/device identifiers
   /// (mug name, mug ID, serial number, last location, device ID) are redacted unless `includeIdentifiers` is true.
   public func exportRedactedDiagnosticsJSON(includeIdentifiers: Bool = false) -> String {
      struct Snapshot: Encodable {
         let exportedUtc: String
         let connectionState: String
         let isSimulated: Bool
         let deviceId: String
         let mugName: String
         let model: String
         let currentTempDisplay: String
         let targetTempDisplay: String
         let liquidState: String
         let batteryDisplay: String
         let firmware: String
         let characteristics: [CharEntry]
      }
      struct CharEntry: Encodable {
         let uuid: String
         let name: String
         let hexValue: String
         let decodedValue: String
      }
      let iso = ISO8601DateFormatter()
      let payload = Snapshot(
         exportedUtc: iso.string(from: nowProvider()),
         connectionState: connectionState.rawValue,
         isSimulated: isSimulated,
         deviceId: includeIdentifiers ? connectedDeviceId : "[REDACTED]",
         mugName: includeIdentifiers ? consistentMugName : "[REDACTED]",
         model: modelInfo.displayName,
         currentTempDisplay: currentTempDisplay,
         targetTempDisplay: targetTempDisplay,
         liquidState: liquidStateDisplay,
         batteryDisplay: batteryDisplay,
         firmware: firmwareDisplay,
         characteristics: gattCharacteristics.map { char in
            let isSecret = EmberUuids.isSensitive(char.characteristicUuid)
            let isPersonal = !includeIdentifiers && EmberUuids.isIdentifying(char.characteristicUuid)
            let safeHex = (isSecret || isPersonal) ? "[REDACTED]" : char.displayHex
            let safeValue = (isSecret || isPersonal) ? "[REDACTED]" : char.decodedValue
            return CharEntry(
               uuid: char.characteristicUuid,
               name: char.name,
               hexValue: safeHex,
               decodedValue: safeValue
            )
         }
      )
      let encoder = JSONEncoder()
      encoder.outputFormatting = [.prettyPrinted, .sortedKeys]
      guard let data = try? encoder.encode(payload), let text = String(data: data, encoding: .utf8) else {
         return "{}"
      }
      return text
   }

   // MARK: - Internal Helpers

   private func recordCommandResult(_ result: MugCommandResult) -> MugCommandResult {
      lastWriteSucceeded = result.succeeded
      lastWriteResult = result
      return result
   }

   private func markCharacteristicWrite(_ uuid: String) {
      writeSequence &+= 1
      characteristicWriteSequences[uuid.lowercased()] = writeSequence
   }

   private func validateRawWrite(uuid: String, payload: Data) -> String? {
      switch EmberUuids.characteristicKind(for: uuid) {
      case .targetTemperature:
         guard let celsius = EmberProtocolCodec.decodeTemperatureCelsius(payload) else {
            return "Target temperature raw write requires 2 little-endian bytes."
         }
         guard (try? EmberProtocolCodec.encodeTargetTemperatureCelsius(celsius)) != nil else {
            return "Target temperature must be 0.0°C (Off) or between \(TemperaturePreset.minCelsius)°C and \(TemperaturePreset.maxCelsius)°C."
         }
      case .mugName:
         let decoded = EmberProtocolCodec.decodeMugName(payload)
         guard EmberProtocolCodec.isValidMugName(decoded) else {
            return "Mug name must be 1–16 allowed ASCII characters."
         }
      default:
         break
      }
      return nil
   }

   private func attachEventLoop() {
      let stream = transport.events
      let task = Task { [weak self] in
         for await event in stream {
            guard let self, !Task.isCancelled else { break }
            await self.handleTransportEvent(event)
         }
      }
      tasks.setEventTask(task)
   }

   private func startPolling() {
      let task = Task { [weak self] in
         while !Task.isCancelled {
            let interval = UInt64(self?.settings.pollIntervalSeconds ?? 15) * 1_000_000_000
            try? await Task.sleep(nanoseconds: interval)
            guard let self, !Task.isCancelled, self.isConnected else { break }
            await self.refreshAllCharacteristics()
         }
      }
      tasks.setPollTask(task)
   }

   private func scheduleAutoReconnect(deviceId: String) {
      guard settings.autoReconnect, !isSimulated, !manualDisconnectRequested, !deviceId.isEmpty, isBluetoothAvailable else {
         return
      }
      let sleep = reconnectSleep
      let task = Task { [weak self] in
         let delaysSeconds: [Int] = [2, 4, 8, 15, 15]
         for attempt in 0..<Self.maxAutoReconnectAttempts {
            guard let self, !Task.isCancelled, !self.isConnected, !self.manualDisconnectRequested, self.settings.autoReconnect else {
               return
            }
            if !self.isBluetoothAvailable {
               return
            }
            self.connectionState = .reconnecting
            self.statusMessage = "Reconnecting to mug (attempt \(attempt + 1)/\(Self.maxAutoReconnectAttempts))..."
            do {
               try await sleep(.seconds(delaysSeconds[min(attempt, delaysSeconds.count - 1)]))
            } catch {
               return
            }
            guard !Task.isCancelled, !self.isConnected, !self.manualDisconnectRequested, self.isBluetoothAvailable else {
               return
            }
            await self.connect(deviceId: deviceId)
            if self.isConnected {
               return
            }
         }
         if let self, !self.isConnected {
            self.connectionState = .disconnected
            self.statusMessage = "Auto-reconnect stopped after \(Self.maxAutoReconnectAttempts) attempts."
         }
      }
      tasks.setReconnectTask(task)
   }

   private func handleTransportEvent(_ event: EmberTransportEvent) async {
      switch event {
      case .deviceDiscovered(let mug):
         upsertDiscoveredMug(mug)
         addEvent(.discovery, "Discovered \(mug.localName) (\(mug.modelInfo.displayName)).")
      case .characteristicNotified(let uuid, let payload, _):
         if uuid.lowercased() == EmberUuids.pushEvent {
            let push = EmberProtocolCodec.decodePushEvent(payload)
            addEvent(.pushEvent, "Push event: \(push)")
            await refreshForPushEvent(push)
         } else {
            applyPayload(uuid: uuid, data: payload)
         }
      case .connectionLost(let reason):
         let lostDeviceId = connectedDeviceId
         tasks.setPollTask(nil)
         isConnected = false
         connectionState = .disconnected
         enduranceTracker.handleDisconnect()
         syncEnduranceSnapshot()
         statusMessage = "Connection lost: \(reason)"
         addEvent(.connection, statusMessage)
         scheduleAutoReconnect(deviceId: lostDeviceId)
      case .scanStopped(let reason, let isError):
         isScanning = false
         if !isConnected { connectionState = .disconnected }
         statusMessage = reason
         addEvent(isError ? .error : .discovery, reason)
      case .bluetoothStateChanged(let isAvailable, let description):
         isBluetoothAvailable = isAvailable
         if !isAvailable {
            tasks.setReconnectTask(nil)
            statusMessage = description
            addEvent(.error, description)
         } else if !isConnected && settings.autoReconnect && !manualDisconnectRequested && !settings.lastDeviceId.isEmpty && !isSimulated {
            scheduleAutoReconnect(deviceId: settings.lastDeviceId)
         }
      }
   }

   private func refreshForPushEvent(_ kind: EmberPushEventKind) async {
      guard isConnected else { return }
      var batteryUpdated = false
      switch kind {
      case .batteryChanged, .chargerConnected, .chargerDisconnected:
         batteryUpdated = await readAndApply(EmberUuids.battery)
      case .targetTemperatureChanged:
         _ = await readAndApply(EmberUuids.targetTemperature)
      case .drinkTemperatureChanged:
         _ = await readAndApply(EmberUuids.currentTemperature)
      case .liquidLevelChanged:
         _ = await readAndApply(EmberUuids.liquidLevel)
      case .liquidStateChanged:
         _ = await readAndApply(EmberUuids.liquidState)
      case .batteryVoltageStateChanged:
         _ = await readAndApply(EmberUuids.controlRegisterData)
      case .authInfoNotFound:
         hasUdsk = false
         statusMessage = "Mug requires authentication (UDSK missing). Pair or claim the mug to enable writes."
         addEvent(.error, statusMessage)
      default:
         break
      }
      lastSyncUtc = nowProvider()
      recordTelemetrySample(batteryUpdated: batteryUpdated)
      evaluateAlerts()
   }

   @discardableResult
   private func readAndApply(_ uuid: String) async -> Bool {
      if let data = try? await transport.readCharacteristic(uuid: uuid), !data.isEmpty {
         applyPayload(uuid: uuid, data: data)
         return true
      }
      return false
   }

   private func applyPayload(uuid: String, data: Data) {
      switch EmberUuids.characteristicKind(for: uuid) {
      case .mugName:
         mugName = EmberProtocolCodec.decodeMugName(data)
      case .currentTemperature:
         currentTempCelsius = EmberProtocolCodec.decodeTemperatureCelsius(data)
      case .targetTemperature:
         if let target = EmberProtocolCodec.decodeTemperatureCelsius(data) {
            targetTempCelsius = target
            if target > 0 {
               lastActiveTargetCelsius = target
            }
         }
      case .temperatureUnit:
         if let unit = EmberProtocolCodec.decodeTemperatureUnit(data) {
            temperatureUnit = unit
         }
      case .liquidLevel:
         liquidLevelRaw = EmberProtocolCodec.decodeLiquidLevel(data)
      case .dateTimeAndZone:
         mugDateTime = EmberProtocolCodec.decodeDateTimeZone(data)?.date
      case .battery:
         battery = EmberBatteryInfo.fromBytes(data)
      case .liquidState:
         liquidState = EmberProtocolCodec.decodeLiquidState(data)
      case .volume:
         volumeLevel = EmberProtocolCodec.decodeVolumeLevel(data)
      case .firmware:
         firmware = EmberFirmwareInfo.fromBytes(data)
      case .mugId:
         mugMeta = EmberMugMeta.fromBytes(data)
      case .udsk:
         hasUdsk = EmberProtocolCodec.decodeUdsk(data) != nil
      case .controlRegisterData:
         batteryVoltage = EmberProtocolCodec.decodeBatteryVoltage(data)
      case .ledColor:
         if let color = EmberLedColor.fromBytes(data) {
            ledColor = color
         }
      default:
         break
      }
   }

   private func recordTelemetrySample(batteryUpdated: Bool) {
      let now = nowProvider()
      telemetryHistory.append(MugTelemetrySample(
         timestampUtc: now,
         currentTempCelsius: currentTempCelsius,
         targetTempCelsius: targetTempCelsius,
         batteryPercent: battery?.percent,
         liquidState: liquidState
      ))
      if telemetryHistory.count > Self.maxHistorySamples {
         telemetryHistory.removeFirst(telemetryHistory.count - Self.maxHistorySamples)
      }
      if batteryUpdated, !connectedDeviceId.isEmpty {
         enduranceTracker.observe(
            mugKey: connectedDeviceId,
            mugName: consistentMugName,
            timestampUtc: now,
            currentTempCelsius: currentTempCelsius,
            targetTempCelsius: targetTempCelsius,
            liquidState: liquidState,
            battery: battery
         )
         syncEnduranceSnapshot()
      }
   }

   private func syncEnduranceSnapshot() {
      batteryEndurance = enduranceTracker.buildSummary(for: connectedDeviceId)
      batteryEnduranceTrials = enduranceTracker.trials(for: connectedDeviceId)
      guidedCalibrationState = enduranceTracker.guidedState
      guidedCalibrationMessage = enduranceTracker.guidedStatusMessage
   }

   private func evaluateAlerts() {
      var updated = settings
      let alerts = alertEvaluator.evaluate(
         settings: &updated,
         mugName: consistentMugName,
         liquidState: liquidState,
         targetTempCelsius: targetTempCelsius,
         unit: temperatureUnit,
         battery: battery,
         deviceId: connectedDeviceId
      )
      if updated != settings {
         settings = updated
         if persistAlertState {
            saveSettings()
         }
      }
      for alert in alerts {
         onAlert?(alert)
      }
   }

   private func upsertDiscoveredMug(_ mug: DiscoveredMug) {
      if let index = discoveredMugs.firstIndex(where: { $0.id == mug.id }) {
         discoveredMugs[index] = mug
      } else {
         discoveredMugs.append(mug)
      }
   }

   private func resetTelemetry() {
      connectedDeviceId = ""
      connectedRssi = nil
      modelInfo = .unknown
      mugName = ""
      currentTempCelsius = nil
      targetTempCelsius = nil
      lastActiveTargetCelsius = TemperaturePreset.defaultCelsius
      liquidState = .unknown
      liquidLevelRaw = nil
      battery = nil
      batteryVoltage = nil
      ledColor = .white
      volumeLevel = nil
      firmware = nil
      mugMeta = nil
      mugDateTime = nil
      hasUdsk = false
      lastSyncUtc = nil
      lastRefreshSucceeded = false
      gattCharacteristics.removeAll()
      telemetryHistory.removeAll()
      alertEvaluator.reset()
   }

   private func addEvent(_ kind: ProtocolEventKind, _ message: String) {
      protocolEvents.insert(ProtocolEventEntry(timestampUtc: nowProvider(), kind: kind, message: message), at: 0)
      if protocolEvents.count > Self.maxProtocolEvents {
         protocolEvents.removeLast(protocolEvents.count - Self.maxProtocolEvents)
      }
   }
}

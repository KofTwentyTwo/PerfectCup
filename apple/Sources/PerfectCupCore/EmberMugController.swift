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

   public private(set) var connectionState: ConnectionState = .disconnected
   public private(set) var isSimulated: Bool
   public private(set) var isScanning = false
   public private(set) var isConnected = false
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
   public private(set) var statusMessage = "Ready. Scan for nearby Ember mugs or connect the Demo Mug."
   public private(set) var gattCharacteristics: [GattCharacteristicSnapshot] = []
   public private(set) var protocolEvents: [ProtocolEventEntry] = []
   public private(set) var telemetryHistory: [MugTelemetrySample] = []
   public private(set) var lastWriteSucceeded = false
   public var settings: AppSettings

   public var onAlert: (@MainActor (MugAlert) -> Void)?

   private final class ManagedTaskHolder: @unchecked Sendable {
      private let lock = NSLock()
      private var eventTask: Task<Void, Never>?
      private var pollTask: Task<Void, Never>?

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

      func cancelAll() {
         lock.lock()
         let e = eventTask
         let p = pollTask
         eventTask = nil
         pollTask = nil
         lock.unlock()
         e?.cancel()
         p?.cancel()
      }
   }

   private var transport: any EmberBluetoothTransport
   private let settingsStore: AppSettingsStore
   private let enduranceTracker: BatteryEnduranceTracker
   private let alertEvaluator = MugAlertEvaluator()
   private let nowProvider: @Sendable () -> Date
   private let tasks = ManagedTaskHolder()
   private var lastActiveTargetCelsius: Double = TemperaturePreset.defaultCelsius

   public init(
      transport: any EmberBluetoothTransport,
      settingsStore: AppSettingsStore = AppSettingsStore(),
      enduranceStore: BatteryEnduranceStore = BatteryEnduranceStore(),
      nowProvider: @escaping @Sendable () -> Date = { Date() }
   ) {
      self.transport = transport
      self.isSimulated = transport.isSimulated
      self.settingsStore = settingsStore
      self.settings = settingsStore.load()
      self.enduranceTracker = BatteryEnduranceTracker(store: enduranceStore)
      self.nowProvider = nowProvider
      attachEventLoop()
   }

   deinit {
      tasks.cancelAll()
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

   public var batteryEndurance: BatteryEnduranceSummary {
      enduranceTracker.buildSummary(for: connectedDeviceId)
   }

   public var batteryEnduranceTrials: [BatteryEnduranceTrial] {
      enduranceTracker.trials(for: connectedDeviceId)
   }

   public var guidedCalibrationState: GuidedCalibrationState {
      enduranceTracker.guidedState
   }

   public var guidedCalibrationMessage: String {
      enduranceTracker.guidedStatusMessage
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
      do {
         if isScanning {
            await transport.stopScanning()
            isScanning = false
         }
         if !connectedDeviceId.isEmpty && connectedDeviceId != deviceId {
            resetTelemetry()
         }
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
      tasks.setPollTask(nil)
      await transport.disconnect()
      enduranceTracker.handleDisconnect()
      resetTelemetry()
      connectionState = .disconnected
      isConnected = false
      if clearRememberedDevice && !isSimulated {
         settings.lastDeviceId = ""
         settings.lastDeviceName = ""
         saveSettings()
      }
      statusMessage = "Disconnected."
      addEvent(.connection, "Disconnected from mug.")
   }

   // MARK: - Telemetry & Controls

   public func refreshAllCharacteristics() async {
      guard isConnected else { return }
      do {
         let snapshots = try await transport.readAllCharacteristics()
         gattCharacteristics = snapshots
         for snap in snapshots where snap.readError == nil && !snap.rawBytes.isEmpty {
            applyPayload(uuid: snap.characteristicUuid, data: snap.rawBytes)
         }
         lastSyncUtc = nowProvider()
         recordTelemetrySample()
         evaluateAlerts()
         addEvent(.gattRead, "Refreshed \(snapshots.count) GATT characteristics (\(currentTempDisplay) -> \(targetTempDisplay)).")
      } catch {
         statusMessage = "Refresh failed: \(error.localizedDescription)"
         addEvent(.error, statusMessage)
      }
   }

   public func setTargetTemperatureCelsius(_ celsius: Double) async {
      guard isConnected else { return }
      do {
         let payload = try EmberProtocolCodec.encodeTargetTemperatureCelsius(celsius)
         try await transport.writeCharacteristic(uuid: EmberUuids.targetTemperature, payload: payload)
         targetTempCelsius = celsius
         if celsius > 0 {
            lastActiveTargetCelsius = celsius
         }
         lastWriteSucceeded = true
         let display = celsius == 0 ? "Heater Off" : EmberProtocolCodec.formatTemperature(celsius, unit: temperatureUnit)
         statusMessage = "Target set to \(display)."
         addEvent(.gattWrite, "Wrote target temperature: \(display)")
         await refreshAllCharacteristics()
      } catch {
         lastWriteSucceeded = false
         statusMessage = "Failed to set target temperature: \(error.localizedDescription)"
         addEvent(.error, statusMessage)
      }
   }

   public func toggleHeater() async {
      await setTargetTemperatureCelsius(isHeaterOn ? 0.0 : lastActiveTargetCelsius)
   }

   public func applyPreset(_ preset: TemperaturePreset) async {
      await setTargetTemperatureCelsius(preset.temperatureCelsius)
   }

   public func setTemperatureUnit(_ unit: EmberTemperatureUnit) async {
      guard isConnected else {
         temperatureUnit = unit
         return
      }
      do {
         let payload = EmberProtocolCodec.encodeTemperatureUnit(unit)
         try await transport.writeCharacteristic(uuid: EmberUuids.temperatureUnit, payload: payload)
         temperatureUnit = unit
         lastWriteSucceeded = true
         statusMessage = "Display unit set to \(unit.symbol)."
         addEvent(.gattWrite, statusMessage)
         await refreshAllCharacteristics()
      } catch {
         lastWriteSucceeded = false
         statusMessage = "Failed to update unit: \(error.localizedDescription)"
         addEvent(.error, statusMessage)
      }
   }

   public func setLedColor(_ color: EmberLedColor) async {
      guard isConnected else { return }
      do {
         try await transport.writeCharacteristic(uuid: EmberUuids.ledColor, payload: color.bytes)
         ledColor = color
         lastWriteSucceeded = true
         statusMessage = "LED colour updated to \(color.hex)."
         addEvent(.gattWrite, statusMessage)
         await refreshAllCharacteristics()
      } catch {
         lastWriteSucceeded = false
         statusMessage = "Failed to set LED colour: \(error.localizedDescription)"
         addEvent(.error, statusMessage)
      }
   }

   public func setMugName(_ name: String) async {
      guard isConnected else { return }
      do {
         let payload = try EmberProtocolCodec.encodeMugName(name)
         try await transport.writeCharacteristic(uuid: EmberUuids.mugName, payload: payload)
         mugName = name
         lastWriteSucceeded = true
         statusMessage = "Mug renamed to \(name)."
         addEvent(.gattWrite, statusMessage)
         await refreshAllCharacteristics()
      } catch {
         lastWriteSucceeded = false
         statusMessage = "Invalid mug name or write failed."
         addEvent(.error, statusMessage)
      }
   }

   public func setVolumeLevel(_ level: EmberVolumeLevel) async {
      guard isConnected else { return }
      do {
         let payload = EmberProtocolCodec.encodeVolumeLevel(level)
         try await transport.writeCharacteristic(uuid: EmberUuids.volume, payload: payload)
         volumeLevel = level
         lastWriteSucceeded = true
         statusMessage = "Travel mug volume set to \(level.displayName)."
         addEvent(.gattWrite, statusMessage)
         await refreshAllCharacteristics()
      } catch {
         lastWriteSucceeded = false
         statusMessage = "Failed to set volume: \(error.localizedDescription)"
         addEvent(.error, statusMessage)
      }
   }

   public func writeRawHex(uuid: String, hexText: String) async -> Bool {
      guard isConnected else { return false }
      guard let bytes = EmberProtocolCodec.parseHexBytes(hexText) else {
         statusMessage = "Invalid hex bytes. Use space-separated hex pairs (1–64 bytes)."
         return false
      }
      do {
         try await transport.writeCharacteristic(uuid: uuid, payload: bytes)
         lastWriteSucceeded = true
         addEvent(.gattWrite, "Raw write to \(EmberUuids.characteristicName(for: uuid)): \(EmberProtocolCodec.formatHex(bytes))")
         await refreshAllCharacteristics()
         return true
      } catch {
         lastWriteSucceeded = false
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
      await setTargetTemperatureCelsius(targetTempCelsius)
      guard lastWriteSucceeded else { return false }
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
      statusMessage = enduranceTracker.guidedStatusMessage
      return true
   }

   public func cancelGuidedCalibration() {
      enduranceTracker.cancelGuidedCalibration()
      statusMessage = enduranceTracker.guidedStatusMessage
   }

   public func resetBatteryEnduranceHistory() {
      guard !connectedDeviceId.isEmpty else { return }
      let saved = enduranceTracker.resetForMug(connectedDeviceId)
      statusMessage = saved ? "Cleared saved battery endurance history." : "Could not save battery history changes."
   }

   public func saveSettings() {
      settings.sanitize()
      settingsStore.save(settings)
   }

   /// Exports a redacted diagnostics snapshot (DSK and UDSK are never emitted raw).
   public func exportRedactedDiagnosticsJSON() -> String {
      struct Snapshot: Encodable {
         let exportedUtc: String
         let connectionState: String
         let isSimulated: Bool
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
         let decodedValue: String
      }
      let iso = ISO8601DateFormatter()
      let payload = Snapshot(
         exportedUtc: iso.string(from: nowProvider()),
         connectionState: connectionState.rawValue,
         isSimulated: isSimulated,
         model: modelInfo.displayName,
         currentTempDisplay: currentTempDisplay,
         targetTempDisplay: targetTempDisplay,
         liquidState: liquidStateDisplay,
         batteryDisplay: batteryDisplay,
         firmware: firmwareDisplay,
         characteristics: gattCharacteristics.map { char in
            let kind = EmberUuids.characteristicKind(for: char.characteristicUuid)
            let safeValue = (kind == .dsk || kind == .udsk) ? "(redacted)" : char.decodedValue
            return CharEntry(uuid: char.characteristicUuid, name: char.name, decodedValue: safeValue)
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
         tasks.setPollTask(nil)
         isConnected = false
         connectionState = .disconnected
         enduranceTracker.handleDisconnect()
         statusMessage = "Connection lost: \(reason)"
         addEvent(.connection, statusMessage)
      case .scanStopped(let reason, let isError):
         isScanning = false
         if !isConnected { connectionState = .disconnected }
         statusMessage = reason
         addEvent(isError ? .error : .discovery, reason)
      case .bluetoothStateChanged(let isAvailable, let description):
         if !isAvailable {
            statusMessage = description
            addEvent(.error, description)
         }
      }
   }

   private func refreshForPushEvent(_ kind: EmberPushEventKind) async {
      guard isConnected else { return }
      switch kind {
      case .batteryChanged:
         await readAndApply(EmberUuids.battery)
      case .chargerConnected, .chargerDisconnected:
         await readAndApply(EmberUuids.battery)
      case .targetTemperatureChanged:
         await readAndApply(EmberUuids.targetTemperature)
      case .drinkTemperatureChanged:
         await readAndApply(EmberUuids.currentTemperature)
      case .liquidLevelChanged:
         await readAndApply(EmberUuids.liquidLevel)
      case .liquidStateChanged:
         await readAndApply(EmberUuids.liquidState)
      case .batteryVoltageStateChanged:
         await readAndApply(EmberUuids.controlRegisterData)
      default:
         break
      }
      lastSyncUtc = nowProvider()
      recordTelemetrySample()
      evaluateAlerts()
   }

   private func readAndApply(_ uuid: String) async {
      if let data = try? await transport.readCharacteristic(uuid: uuid), !data.isEmpty {
         applyPayload(uuid: uuid, data: data)
      }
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

   private func recordTelemetrySample() {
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
      if !connectedDeviceId.isEmpty {
         enduranceTracker.observe(
            mugKey: connectedDeviceId,
            mugName: consistentMugName,
            timestampUtc: now,
            currentTempCelsius: currentTempCelsius,
            targetTempCelsius: targetTempCelsius,
            liquidState: liquidState,
            battery: battery
         )
      }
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
         saveSettings()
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

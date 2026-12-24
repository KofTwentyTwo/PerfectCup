// Copyright (c) 2026 James Maes (KofTwentyTwo)
// SPDX-License-Identifier: MIT

import Foundation
import Testing
@testable import PerfectCupCore

@Suite("EmberProtocolCodec & Shared Vectors")
struct EmberProtocolCodecTests {
   private struct SharedVectors: Decodable {
      struct Services: Decodable {
         let standard: String
         let travelMug: String
         let travelMugAlt: String
      }
      struct TempVec: Decodable {
         let hex: String
         let celsius: Double
      }
      struct BatteryVec: Decodable {
         let hex: String
         let percent: Int
         let onChargingBase: Bool
         let temperatureCelsius: Double?
      }
      struct FirmwareVec: Decodable {
         let hex: String
         let firmwareVersion: Int
         let hardwareVersion: Int
         let bootloaderVersion: Int
      }
      struct MugMetaVec: Decodable {
         let hex: String
         let mugIdBase64: String
         let serialNumber: String
      }
      struct LedVec: Decodable {
         let hex: String
         let rgbaHex: String
         let r: UInt8
         let g: UInt8
         let b: UInt8
         let a: UInt8
      }
      struct ModelAdvVec: Decodable {
         let companyId: UInt16
         let hex: String
         let services: [String]
         let localName: String
         let model: String
         let colour: String
      }
      struct LiquidStateVec: Decodable {
         let byte: UInt8
         let state: String
         let label: String
      }
      struct PushEventVec: Decodable {
         let byte: UInt8
         let kind: String
      }
      let services: Services
      let temperatureVectors: [TempVec]
      let batteryVectors: [BatteryVec]
      let firmwareVectors: [FirmwareVec]
      let mugMetaVectors: [MugMetaVec]
      let ledColorVectors: [LedVec]
      let modelAdvertisementVectors: [ModelAdvVec]
      let liquidStates: [LiquidStateVec]
      let pushEvents: [PushEventVec]
   }

   private static func locateSharedVectorsURL() throws -> URL {
      let sourceFile = URL(fileURLWithPath: #filePath)
      var dir = sourceFile.deletingLastPathComponent()
      for _ in 0..<8 {
         let candidate = dir.appendingPathComponent("shared/protocol/ember-vectors.json")
         if FileManager.default.fileExists(atPath: candidate.path) {
            return candidate
         }
         dir.deleteLastPathComponent()
      }
      throw NSError(domain: "PerfectCupCoreTests", code: 1, userInfo: [NSLocalizedDescriptionKey: "Could not locate shared/protocol/ember-vectors.json"])
   }

   @Test("Canonical shared/protocol/ember-vectors.json vectors match codec exactly")
   func canonicalSharedVectors() throws {
      let url = try Self.locateSharedVectorsURL()
      let data = try Data(contentsOf: url)
      let vectors = try JSONDecoder().decode(SharedVectors.self, from: data)

      #expect(EmberUuids.standardService == vectors.services.standard)
      #expect(EmberUuids.travelMugService == vectors.services.travelMug)
      #expect(EmberUuids.travelMugServiceAlt == vectors.services.travelMugAlt)

      for vec in vectors.temperatureVectors {
         let bytes = try #require(EmberProtocolCodec.parseHexBytes(vec.hex))
         #expect(EmberProtocolCodec.decodeTemperatureCelsius(bytes) == vec.celsius)
         let encoded = try EmberProtocolCodec.encodeTargetTemperatureCelsius(vec.celsius)
         #expect(encoded == bytes)
      }

      for vec in vectors.batteryVectors {
         let bytes = try #require(EmberProtocolCodec.parseHexBytes(vec.hex))
         let info = try #require(EmberBatteryInfo.fromBytes(bytes))
         #expect(info.percent == vec.percent)
         #expect(info.onChargingBase == vec.onChargingBase)
         #expect(info.temperatureCelsius == vec.temperatureCelsius)
      }

      for vec in vectors.firmwareVectors {
         let bytes = try #require(EmberProtocolCodec.parseHexBytes(vec.hex))
         let fw = try #require(EmberFirmwareInfo.fromBytes(bytes))
         #expect(fw.firmwareVersion == vec.firmwareVersion)
         #expect(fw.hardwareVersion == vec.hardwareVersion)
         #expect(fw.bootloaderVersion == vec.bootloaderVersion)
      }

      for vec in vectors.mugMetaVectors {
         let bytes = try #require(EmberProtocolCodec.parseHexBytes(vec.hex))
         let meta = try #require(EmberMugMeta.fromBytes(bytes))
         #expect(meta.mugId == vec.mugIdBase64)
         #expect(meta.serialNumber == vec.serialNumber)
      }

      for vec in vectors.ledColorVectors {
         let bytes = try #require(EmberProtocolCodec.parseHexBytes(vec.hex))
         let led = try #require(EmberLedColor.fromBytes(bytes))
         #expect(led.rgbaHex == vec.rgbaHex)
         #expect(led.red == vec.r)
         #expect(led.green == vec.g)
         #expect(led.blue == vec.b)
         #expect(led.alpha == vec.a)
      }

      for vec in vectors.modelAdvertisementVectors {
         let bytes = try #require(EmberProtocolCodec.parseHexBytes(vec.hex))
         let info = EmberProtocolCodec.decodeModelInfo(
            companyId: vec.companyId,
            manufacturerData: bytes,
            serviceUuids: vec.services,
            localName: vec.localName
         )
         #expect(info.model.rawValue == vec.model)
         #expect(info.colour.rawValue == vec.colour)
      }

      for vec in vectors.liquidStates {
         let decoded = EmberProtocolCodec.decodeLiquidState(Data([vec.byte]))
         #expect("\(decoded)" == vec.state)
         #expect(EmberProtocolCodec.formatLiquidState(decoded) == vec.label)
      }

      for vec in vectors.pushEvents {
         let decoded = EmberProtocolCodec.decodePushEvent(Data([vec.byte]))
         #expect("\(decoded)" == vec.kind)
      }

      #expect(throws: EmberCodecError.self) {
         _ = try EmberProtocolCodec.encodeTargetTemperatureCelsius(48.5)
      }
      #expect(throws: EmberCodecError.self) {
         _ = try EmberProtocolCodec.encodeTargetTemperatureCelsius(64.0)
      }
   }

   @Test("BLE parser fuzz suite handles 3,000 deterministic untrusted inputs without trapping")
   func bleParserFuzzSuite() {
      var seed: UInt64 = 0x5045_5246_4543_5422
      func nextByte() -> UInt8 {
         seed = seed &* 6_364_136_223_846_793_005 &+ 1_442_695_040_888_963_407
         return UInt8((seed >> 33) & 0xFF)
      }

      for iteration in 0..<3_000 {
         let length = iteration % 24
         var bytes = [UInt8]()
         bytes.reserveCapacity(length)
         for _ in 0..<length {
            bytes.append(nextByte())
         }
         let data = Data(bytes)
         _ = EmberProtocolCodec.decodeTemperatureCelsius(data)
         _ = EmberProtocolCodec.decodeTemperatureUnit(data)
         _ = EmberProtocolCodec.decodeLiquidState(data)
         _ = EmberProtocolCodec.decodeLiquidLevel(data)
         _ = EmberProtocolCodec.decodeMugName(data)
         _ = EmberProtocolCodec.decodeDateTimeZone(data)
         _ = EmberProtocolCodec.decodeDsk(data)
         _ = EmberProtocolCodec.decodeUdsk(data)
         _ = EmberProtocolCodec.decodeVolumeLevel(data)
         _ = EmberProtocolCodec.decodeBatteryVoltage(data)
         _ = EmberProtocolCodec.decodePushEvent(data)
         _ = EmberBatteryInfo.fromBytes(data)
         _ = EmberFirmwareInfo.fromBytes(data)
         _ = EmberMugMeta.fromBytes(data)
         _ = EmberLedColor.fromBytes(data)
         _ = EmberProtocolCodec.decodeModelInfo(
            companyId: EmberUuids.emberCompanyId,
            manufacturerData: data,
            serviceUuids: [EmberUuids.standardService],
            localName: nil
         )
         for kind in EmberCharacteristicKind.allCases {
            _ = EmberProtocolCodec.describeCharacteristicValue(uuid: EmberUuids.forCharacteristic(kind), data: data)
         }
      }
   }
}

@Suite("EmberMugController, Security Redaction, Alerts & Endurance")
struct EmberMugControllerTests {
   @MainActor
   @Test("Demo Mug connects, redacts DSK/UDSK hex & personal identifiers by default, and validates raw writes")
   func demoMugLifecycleAndSecurityRedaction() async {
      let tempDir = FileManager.default.temporaryDirectory.appendingPathComponent("pc-test-\(UUID().uuidString)", isDirectory: true)
      let settingsStore = AppSettingsStore(fileURL: tempDir.appendingPathComponent("settings.json"))
      let enduranceStore = BatteryEnduranceStore(fileURL: tempDir.appendingPathComponent("endurance.json"))
      let controller = EmberMugController(
         transport: SimulatedEmberTransport(),
         settingsStore: settingsStore,
         enduranceStore: enduranceStore
      )

      await controller.connectDemoMug()
      #expect(controller.isConnected == true)
      #expect(controller.lastRefreshSucceeded == true)
      #expect(controller.consistentMugName == "Desk Mug")
      #expect(controller.currentTempCelsius == 56.5)
      #expect(controller.targetTempCelsius == 57.5)
      #expect(controller.hasUdsk == true)

      // Verify C1: DSK and UDSK snapshots MUST redact hexValue and displayHex (never raw secret bytes).
      let dskSnap = controller.gattCharacteristics.first { $0.characteristicUuid == EmberUuids.dsk }
      let udskSnap = controller.gattCharacteristics.first { $0.characteristicUuid == EmberUuids.udsk }
      #expect(dskSnap?.displayHex == "[REDACTED]")
      #expect(dskSnap?.hexValue == "[REDACTED]")
      #expect(udskSnap?.displayHex == "[REDACTED]")
      #expect(udskSnap?.hexValue == "[REDACTED]")

      // Verify M5: raw target temperature write rejects out-of-range payloads (e.g. 80.0 C = 0x1F40 -> 40 1F).
      let unsafeTargetWrite = await controller.writeRawHex(uuid: EmberUuids.targetTemperature, hexText: "40 1F")
      #expect(unsafeTargetWrite == false)

      // Verify C1: raw write to UDSK never logs the raw hex in protocolEvents.
      let udskRawWrite = await controller.writeRawHex(uuid: EmberUuids.udsk, hexText: "DE AD BE EF")
      #expect(udskRawWrite == true)
      #expect(controller.protocolEvents.allSatisfy { !$0.message.contains("DE AD BE EF") })

      await controller.setTargetTemperatureCelsius(60.0)
      #expect(controller.targetTempCelsius == 60.0)
      #expect(controller.lastWriteSucceeded == true)

      await controller.toggleHeater()
      #expect(controller.isHeaterOn == false)
      #expect(controller.targetTempCelsius == 0.0)

      await controller.toggleHeater()
      #expect(controller.isHeaterOn == true)
      #expect(controller.targetTempCelsius == 60.0)

      // Verify H11: default diagnostics export is share-safe (redacts identifiers AND DSK/UDSK).
      let shareSafe = controller.exportRedactedDiagnosticsJSON()
      #expect(shareSafe.contains("[REDACTED]"))
      #expect(!shareSafe.contains("Desk Mug"))
      #expect(!shareSafe.contains("CM19P-SIM0001"))
      #expect(!shareSafe.contains("SIMULATED-UDSK"))
      #expect(!shareSafe.contains("44 53 4B"))

      let detailed = controller.exportRedactedDiagnosticsJSON(includeIdentifiers: true)
      #expect(detailed.contains("Desk Mug"))
      #expect(!detailed.contains("SIMULATED-UDSK"))
      #expect(!detailed.contains("44 53 4B"))

      // Verify M7: disconnect resets lastActiveTargetCelsius so old mug target doesn't leak.
      await controller.disconnect()
      #expect(controller.isConnected == false)
      #expect(controller.lastActiveTargetCelsius == TemperaturePreset.defaultCelsius)
      try? FileManager.default.removeItem(at: tempDir)
   }

   @MainActor
   @Test("TargetAdjustmentCoordinator coalesces rapid steps, preempts on Heater Off, flushes once, and isolates sessions")
   func targetAdjustmentCoordinatorBehavior() async {
      var commits: [Double] = []
      let coordinator = TargetAdjustmentCoordinator(
         commitTarget: { target in
            commits.append(target)
            return .success(confirmedTargetCelsius: target)
         },
         debounceDuration: .milliseconds(25)
      )

      coordinator.resetForSession(deviceId: "mug-A", generation: 1, confirmedTargetCelsius: 55.0)
      // 6 rapid Celsius taps (+0.5 each -> 58.0 C) should coalesce into 1 write.
      for _ in 0..<6 {
         _ = coordinator.stepTarget(steps: 1, unit: .celsius)
      }
      #expect(coordinator.effectiveTargetCelsius == 58.0)
      #expect(commits.isEmpty)

      // Flush commits immediately without waiting for timer, and a second flush does not duplicate writes.
      let firstFlush = await coordinator.flush()
      #expect(firstFlush.succeeded == true)
      #expect(commits == [58.0])
      _ = await coordinator.flush()
      #expect(commits == [58.0])

      // Heater Off preempts a pending step immediately.
      _ = coordinator.stepTarget(steps: 1, unit: .celsius)
      #expect(coordinator.effectiveTargetCelsius == 58.5)
      let offResult = await coordinator.commitImmediateTarget(0.0)
      #expect(offResult.succeeded == true)
      #expect(coordinator.effectiveTargetCelsius == 0.0)
      #expect(commits == [58.0, 0.0])

      // Switching sessions cancels pending debounced writes so old mug changes never hit new mug.
      coordinator.resetForSession(deviceId: "mug-A", generation: 1, confirmedTargetCelsius: 55.0)
      _ = coordinator.stepTarget(steps: 2, unit: .celsius)
      coordinator.resetForSession(deviceId: "mug-B", generation: 2, confirmedTargetCelsius: 60.0)
      try? await Task.sleep(for: .milliseconds(60))
      #expect(coordinator.effectiveTargetCelsius == 60.0)
      #expect(commits == [58.0, 0.0])
   }

   @Test("Alert evaluator triggers target reached and low battery with hysteresis")
   func alertEvaluatorTransitions() {
      var settings = AppSettings()
      let evaluator = MugAlertEvaluator()

      let first = evaluator.evaluate(
         settings: &settings,
         mugName: "Desk Mug",
         liquidState: .heating,
         targetTempCelsius: 57.0,
         unit: .fahrenheit,
         battery: EmberBatteryInfo(percent: 40, onChargingBase: false, temperatureCelsius: 35.0),
         deviceId: "mug-1"
      )
      #expect(first.isEmpty)

      let reached = evaluator.evaluate(
         settings: &settings,
         mugName: "Desk Mug",
         liquidState: .targetTemperature,
         targetTempCelsius: 57.0,
         unit: .fahrenheit,
         battery: EmberBatteryInfo(percent: 14, onChargingBase: false, temperatureCelsius: 35.0),
         deviceId: "mug-1"
      )
      #expect(reached.count == 2)
      #expect(reached[0].kind == .targetTemperatureReached)
      #expect(reached[1].kind == .lowBattery)

      let repeated = evaluator.evaluate(
         settings: &settings,
         mugName: "Desk Mug",
         liquidState: .targetTemperature,
         targetTempCelsius: 57.0,
         unit: .fahrenheit,
         battery: EmberBatteryInfo(percent: 13, onChargingBase: false, temperatureCelsius: 35.0),
         deviceId: "mug-1"
      )
      #expect(repeated.isEmpty)
   }

   @Test("Battery endurance tracker completes a guided calibration run")
   func guidedCalibrationCompletion() {
      let tempDir = FileManager.default.temporaryDirectory.appendingPathComponent("pc-end-\(UUID().uuidString)", isDirectory: true)
      let tracker = BatteryEnduranceTracker(store: BatteryEnduranceStore(fileURL: tempDir.appendingPathComponent("e.json")))
      tracker.startGuidedCalibration(mugKey: "mug-1", mugName: "Desk Mug", targetTempCelsius: 57.2)
      #expect(tracker.guidedState == .waitingForPrep)

      let t0 = Date(timeIntervalSince1970: 1_760_000_000)
      _ = tracker.observe(
         mugKey: "mug-1",
         mugName: "Desk Mug",
         timestampUtc: t0,
         currentTempCelsius: 57.2,
         targetTempCelsius: 57.2,
         liquidState: .targetTemperature,
         battery: EmberBatteryInfo(percent: 95, onChargingBase: false, temperatureCelsius: 36.0)
      )
      #expect(tracker.guidedState == .running)

      var now = t0
      var completed: BatteryEnduranceTrial?
      for step in 1...18 {
         now = t0.addingTimeInterval(Double(step) * 240.0)
         let pct = max(5, 95 - step * 5)
         completed = tracker.observe(
            mugKey: "mug-1",
            mugName: "Desk Mug",
            timestampUtc: now,
            currentTempCelsius: 57.2,
            targetTempCelsius: 57.2,
            liquidState: .targetTemperature,
            battery: EmberBatteryInfo(percent: pct, onChargingBase: false, temperatureCelsius: 37.5)
         )
      }
      #expect(completed != nil)
      #expect(tracker.guidedState == .completed)
      #expect(tracker.trials(for: "mug-1").count == 1)
      try? FileManager.default.removeItem(at: tempDir)
   }

   @Test("Target temperature stepping coalesces Fahrenheit and Celsius increments within bounds")
   func stepTargetTemperature() {
      #expect(MugDashboardState.stepTargetCelsius(from: nil, steps: 0, unit: .celsius) == 55.0)
      #expect(MugDashboardState.stepTargetCelsius(from: 57.5, steps: 1, unit: .fahrenheit) == 58.06)
      #expect(MugDashboardState.stepTargetCelsius(from: 57.5, steps: 5, unit: .fahrenheit) == 60.28)
      #expect(MugDashboardState.stepTargetCelsius(from: 57.5, steps: -1, unit: .fahrenheit) == 56.94)
      #expect(MugDashboardState.stepTargetCelsius(from: 57.5, steps: 1, unit: .celsius) == 58.0)
      #expect(MugDashboardState.stepTargetCelsius(from: 63.0, steps: 5, unit: .fahrenheit) == TemperaturePreset.maxCelsius)
      #expect(MugDashboardState.stepTargetCelsius(from: 49.0, steps: -5, unit: .celsius) == TemperaturePreset.minCelsius)
   }

   @MainActor
   @Test("Switchable devices combine active, discovered, and saved mugs with duplicate disambiguation")
   func switchableDevicesOrderingAndDisambiguation() async {
      let tempDir = FileManager.default.temporaryDirectory.appendingPathComponent("pc-switch-\(UUID().uuidString)", isDirectory: true)
      let settingsStore = AppSettingsStore(fileURL: tempDir.appendingPathComponent("settings.json"))
      let enduranceStore = BatteryEnduranceStore(fileURL: tempDir.appendingPathComponent("endurance.json"))
      let controller = EmberMugController(
         transport: SimulatedEmberTransport(),
         settingsStore: settingsStore,
         enduranceStore: enduranceStore
      )

      controller.settings.lastDeviceId = "mug-saved-1111"
      controller.settings.mugNames = [
         "mug-saved-1111": "Desk Mug",
         "mug-saved-2222": "Travel Mug"
      ]

      await controller.connectDemoMug()
      let options = controller.switchableDevices
      #expect(options.count == 3)
      #expect(options[0].isActive == true)
      #expect(options[0].isConnected == true)
      #expect(options[0].name.hasPrefix("Desk Mug · "))
      #expect(options[0].detail.hasPrefix("Demo · Monitoring"))
      #expect(options[1].id == "mug-saved-1111")
      #expect(options[1].name == "Desk Mug · 1111")
      #expect(options[1].detail == "Saved")
      #expect(options[2].id == "mug-saved-2222")
      #expect(options[2].name == "Travel Mug")
      #expect(options[2].detail == "Saved")
      try? FileManager.default.removeItem(at: tempDir)
   }
}

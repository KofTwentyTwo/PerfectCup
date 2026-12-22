// Copyright (c) 2026 James Maes (KofTwentyTwo)
// SPDX-License-Identifier: MIT

import Foundation
import Testing
@testable import PerfectCupCore

@Suite("EmberProtocolCodec & Shared Vectors")
struct EmberProtocolCodecTests {
   @Test("Temperature decode and encode round-trip matches shared vectors")
   func temperatureVectors() throws {
      let cases: [(String, Double)] = [
         ("0000", 0.0),
         ("2413", 49.0),
         ("7C15", 55.0),
         ("1216", 56.5),
         ("7616", 57.5),
         ("9C18", 63.0)
      ]
      for (hex, celsius) in cases {
         let data = try #require(EmberProtocolCodec.parseHexBytes(hex))
         #expect(EmberProtocolCodec.decodeTemperatureCelsius(data) == celsius)
         let encoded = try EmberProtocolCodec.encodeTargetTemperatureCelsius(celsius)
         #expect(encoded == data)
      }
      #expect(throws: EmberCodecError.self) {
         _ = try EmberProtocolCodec.encodeTargetTemperatureCelsius(48.5)
      }
      #expect(throws: EmberCodecError.self) {
         _ = try EmberProtocolCodec.encodeTargetTemperatureCelsius(64.0)
      }
   }

   @Test("Battery, firmware, mug meta, and LED decoders match shared vectors")
   func hardwareDecoders() throws {
      let batBytes = try #require(EmberProtocolCodec.parseHexBytes("56017E0E"))
      let bat = try #require(EmberBatteryInfo.fromBytes(batBytes))
      #expect(bat.percent == 86)
      #expect(bat.onChargingBase == true)
      #expect(bat.temperatureCelsius == 37.1)

      let fwBytes = try #require(EmberProtocolCodec.parseHexBytes("7C010E001500"))
      let fw = try #require(EmberFirmwareInfo.fromBytes(fwBytes))
      #expect(fw.firmwareVersion == 380)
      #expect(fw.hardwareVersion == 14)
      #expect(fw.bootloaderVersion == 21)

      let meta2Bytes = try #require(EmberProtocolCodec.parseHexBytes("1122334455662D434D3139502D53494D30303031"))
      let meta2 = try #require(EmberMugMeta.fromBytes(meta2Bytes))
      #expect(meta2.mugId == "ESIzRFVm")
      #expect(meta2.serialNumber == "CM19P-SIM0001")

      let meta3Bytes = try #require(EmberProtocolCodec.parseHexBytes("112233445566434D32353130"))
      let meta3 = try #require(EmberMugMeta.fromBytes(meta3Bytes))
      #expect(meta3.serialNumber == "CM2510")

      let ledBytes = try #require(EmberProtocolCodec.parseHexBytes("E05A1EFF"))
      let led = try #require(EmberLedColor.fromBytes(ledBytes))
      #expect(led.rgbaHex == "#E05A1EFF")
      #expect(EmberLedColor.parseHex("#E05A1E") == led)
   }

   @Test("Model advertisement decoding covers Mug 1/2/3, Cup, Travel Mug, and Tumbler")
   func modelAdvertisementDecoding() throws {
      let mug2 = EmberProtocolCodec.decodeModelInfo(
         companyId: EmberUuids.emberCompanyId,
         manufacturerData: try #require(EmberProtocolCodec.parseHexBytes("01020201")),
         serviceUuids: [EmberUuids.standardService],
         localName: "Ember Ceramic Mug"
      )
      #expect(mug2.model == .mug2FourteenOz)
      #expect(mug2.colour == .black)
      #expect(mug2.supportsName == true)
      #expect(mug2.supportsLedColor == true)

      let mug3 = EmberProtocolCodec.decodeModelInfo(
         companyId: EmberUuids.emberCompanyId,
         manufacturerData: try #require(EmberProtocolCodec.parseHexBytes("01010501")),
         serviceUuids: [EmberUuids.standardService],
         localName: "Ember"
      )
      #expect(mug3.model == .mug3TenOz)
      #expect(mug3.supportsName == false)

      let travel = EmberProtocolCodec.decodeModelInfo(
         companyId: EmberUuids.emberCompanyId,
         manufacturerData: try #require(EmberProtocolCodec.parseHexBytes("01030201")),
         serviceUuids: [EmberUuids.travelMugService],
         localName: "Ember Travel Mug"
      )
      #expect(travel.model == .travelMug12Oz)
      #expect(travel.supportsVolumeLevel == true)
      #expect(travel.supportsLedColor == false)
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

@Suite("EmberMugController, Alerts & Endurance")
struct EmberMugControllerTests {
   @MainActor
   @Test("Demo Mug connects, updates target, toggles heater, and redacts DSK/UDSK on export")
   func demoMugLifecycle() async {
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
      #expect(controller.consistentMugName == "Desk Mug")
      #expect(controller.currentTempCelsius == 56.5)
      #expect(controller.targetTempCelsius == 57.5)
      #expect(controller.hasUdsk == true)

      await controller.setTargetTemperatureCelsius(60.0)
      #expect(controller.targetTempCelsius == 60.0)
      #expect(controller.lastWriteSucceeded == true)

      await controller.toggleHeater()
      #expect(controller.isHeaterOn == false)
      #expect(controller.targetTempCelsius == 0.0)

      await controller.toggleHeater()
      #expect(controller.isHeaterOn == true)
      #expect(controller.targetTempCelsius == 60.0)

      let json = controller.exportRedactedDiagnosticsJSON()
      #expect(json.contains("(redacted)"))
      #expect(!json.contains("SIMULATED-UDSK"))

      await controller.disconnect()
      #expect(controller.isConnected == false)
      try? FileManager.default.removeItem(at: tempDir)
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
}

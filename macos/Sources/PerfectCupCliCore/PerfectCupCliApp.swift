// Copyright (c) 2026 James Maes (KofTwentyTwo)
// SPDX-License-Identifier: MIT

import Foundation
import PerfectCupCore

/// Full-parity command-line interface over `PerfectCupCore` for macOS.
/// Supports every capability exposed in the desktop UI (discovery, live telemetry, target control,
/// stepping, presets, heater toggle, unit/LED/name/volume/clock/UDSK, raw GATT, battery endurance, and settings).
@MainActor
public final class PerfectCupCliApp {
   public static let cliVersion = "1.0.0"

   public struct Output: Sendable, Equatable {
      public let exitCode: Int32
      public let stdout: String
      public let stderr: String

      public init(exitCode: Int32, stdout: String, stderr: String) {
         self.exitCode = exitCode
         self.stdout = stdout
         self.stderr = stderr
      }
   }

   public typealias TransportFactory = @MainActor (_ simulated: Bool) -> any EmberBluetoothTransport

   private let transportFactory: TransportFactory
   private let settingsStore: AppSettingsStore
   private let enduranceStore: BatteryEnduranceStore
   private let nowProvider: @Sendable () -> Date

   public init(
      transportFactory: @escaping TransportFactory = { simulated in
         simulated ? SimulatedEmberTransport() : CoreBluetoothEmberTransport()
      },
      settingsStore: AppSettingsStore = AppSettingsStore(),
      enduranceStore: BatteryEnduranceStore = BatteryEnduranceStore(),
      nowProvider: @escaping @Sendable () -> Date = { Date() }
   ) {
      self.transportFactory = transportFactory
      self.settingsStore = settingsStore
      self.enduranceStore = enduranceStore
      self.nowProvider = nowProvider
   }

   public func run(arguments: [String]) async -> Output {
      var simulated = false
      var json = false
      var includeIdentifiers = false
      var resetFlag = false
      var deviceFilter: String?
      var settingsUpdates: [String: String] = [:]
      var positional: [String] = []

      var index = 0
      while index < arguments.count {
         let arg = arguments[index]
         switch arg {
         case "-h", "--help":
            return Output(exitCode: 0, stdout: Self.usageText, stderr: "")
         case "-v", "--version":
            return Output(exitCode: 0, stdout: "perfectcup \(Self.cliVersion)\n", stderr: "")
         case "--simulated":
            simulated = true
         case "--json":
            json = true
         case "--include-identifiers":
            includeIdentifiers = true
         case "--reset":
            resetFlag = true
         case "--device":
            guard index + 1 < arguments.count else {
               return Output(exitCode: 2, stdout: "", stderr: "Missing value for --device.\n")
            }
            index += 1
            deviceFilter = arguments[index]
         case "--auto-reconnect", "--notifications", "--notify-target", "--low-battery", "--poll-interval":
            guard index + 1 < arguments.count else {
               return Output(exitCode: 2, stdout: "", stderr: "Missing value for \(arg).\n")
            }
            index += 1
            settingsUpdates[arg] = arguments[index]
         default:
            if arg.hasPrefix("--") {
               return Output(exitCode: 2, stdout: "", stderr: "Unknown option: \(arg)\n")
            }
            positional.append(arg)
         }
         index += 1
      }

      guard let command = positional.first?.lowercased() else {
         return Output(exitCode: 0, stdout: Self.usageText, stderr: "")
      }
      let cmdArgs = Array(positional.dropFirst())

      // Commands that only touch local configuration and do not require BLE transport.
      if command == "presets" {
         return handlePresets(json: json)
      }
      if command == "settings" {
         return handleSettings(updates: settingsUpdates, json: json)
      }

      let transport = transportFactory(simulated)
      let controller = EmberMugController(
         transport: transport,
         settingsStore: settingsStore,
         enduranceStore: enduranceStore,
         nowProvider: nowProvider,
         persistAlertState: false
      )
      defer {
         // Ensure disconnect cleanup is handled before exit in caller paths below.
      }

      if command == "scan" {
         let output = await handleScan(controller: controller, simulated: simulated, json: json)
         await controller.disconnect()
         return output
      }

      // Connect to requested (or sole available) mug.
      let selectedId: String
      switch await resolveDevice(controller: controller, simulated: simulated, filter: deviceFilter) {
      case .success(let id):
         selectedId = id
      case .failure(let err):
         await controller.disconnect()
         return Output(exitCode: err.exitCode, stdout: "", stderr: "\(err.message)\n")
      }

      await controller.connect(deviceId: selectedId)
      guard controller.isConnected else {
         await controller.disconnect()
         return Output(exitCode: 1, stdout: "", stderr: "\(controller.statusMessage)\n")
      }
      guard controller.lastRefreshSucceeded else {
         await controller.disconnect()
         return Output(exitCode: 1, stdout: "", stderr: "Connected to mug, but initial GATT refresh failed: \(controller.statusMessage)\n")
      }

      let result: Output
      switch command {
      case "status":
         result = handleStatus(controller: controller, json: json, includeIdentifiers: includeIdentifiers)
      case "set-temp":
         result = await handleSetTemp(controller: controller, args: cmdArgs)
      case "step-temp":
         result = await handleStepTemp(controller: controller, args: cmdArgs)
      case "heater-off":
         let res = await controller.setTargetTemperatureWithResult(0.0)
         result = formatCommandResult(res, successMessage: "Heater turned off.")
      case "heater-on":
         let target = controller.lastActiveTargetCelsius > 0 ? controller.lastActiveTargetCelsius : TemperaturePreset.defaultCelsius
         let res = await controller.setTargetTemperatureWithResult(target)
         result = formatCommandResult(res, successMessage: "Heater resumed to \(controller.targetTempDisplay).")
      case "apply-preset":
         result = await handleApplyPreset(controller: controller, args: cmdArgs)
      case "set-unit":
         result = await handleSetUnit(controller: controller, args: cmdArgs)
      case "set-led":
         result = await handleSetLed(controller: controller, args: cmdArgs)
      case "rename":
         result = await handleRename(controller: controller, args: cmdArgs)
      case "set-volume":
         result = await handleSetVolume(controller: controller, args: cmdArgs)
      case "sync-clock":
         let res = await controller.syncDateTime()
         result = formatCommandResult(res, successMessage: "Synchronized mug clock.")
      case "claim-udsk":
         let res = await controller.claimMugUdsk(cmdArgs.first)
         result = formatCommandResult(res, successMessage: "Claimed mug authentication (UDSK updated).")
      case "read-raw":
         result = await handleReadRaw(controller: controller, args: cmdArgs)
      case "write-raw":
         result = await handleWriteRaw(controller: controller, args: cmdArgs)
      case "battery-history":
         result = handleBatteryHistory(controller: controller, json: json)
      case "battery-test":
         result = handleBatteryTest(controller: controller, reset: resetFlag)
      default:
         result = Output(exitCode: 2, stdout: "", stderr: "Unknown command: \(command)\n\n\(Self.usageText)")
      }

      await controller.disconnect()
      return result
   }

   // MARK: - Device Resolution

   private struct ResolveError: Error {
      let exitCode: Int32
      let message: String
   }

   private func resolveDevice(
      controller: EmberMugController,
      simulated: Bool,
      filter: String?
   ) async -> Result<String, ResolveError> {
      if simulated {
         await controller.loadKnownDevices()
      } else {
         await controller.loadKnownDevices()
         if controller.discoveredMugs.isEmpty {
            await controller.startScan()
            try? await Task.sleep(for: .milliseconds(1500))
            await controller.stopScan()
         }
      }

      let mugs = controller.discoveredMugs
      guard !mugs.isEmpty else {
         return .failure(ResolveError(exitCode: 1, message: "No Ember mugs found. Pair your mug or pass --simulated."))
      }

      if let filter = filter?.trimmingCharacters(in: .whitespacesAndNewlines), !filter.isEmpty {
         let matches = mugs.filter { mug in
            mug.id.localizedCaseInsensitiveCompare(filter) == .orderedSame
               || mug.id.lowercased().contains(filter.lowercased())
               || mug.localName.lowercased().contains(filter.lowercased())
         }
         if matches.isEmpty {
            return .failure(ResolveError(exitCode: 2, message: "No discovered Ember mug matches --device '\(filter)'."))
         }
         if matches.count > 1 {
            let listing = matches.map { "\($0.localName) (\($0.id))" }.joined(separator: ", ")
            return .failure(ResolveError(exitCode: 2, message: "Ambiguous --device '\(filter)' matched multiple mugs: \(listing)"))
         }
         return .success(matches[0].id)
      }

      if mugs.count == 1 {
         return .success(mugs[0].id)
      }

      let saved = controller.settings.lastDeviceId
      if !saved.isEmpty, mugs.contains(where: { $0.id == saved }) {
         return .success(saved)
      }

      let listing = mugs.map { "\($0.localName) (\($0.id))" }.joined(separator: ", ")
      return .failure(ResolveError(exitCode: 2, message: "Multiple Ember mugs found (\(listing)). Pass --device <id-or-name> to choose one."))
   }

   // MARK: - Command Handlers

   private func handleScan(controller: EmberMugController, simulated: Bool, json: Bool) async -> Output {
      await controller.loadKnownDevices()
      if !simulated {
         await controller.startScan()
         try? await Task.sleep(for: .milliseconds(1500))
         await controller.stopScan()
      }

      if json {
         struct ScanRow: Encodable {
            let id: String
            let name: String
            let model: String
            let colour: String
            let rssi: Int?
            let isPaired: Bool
         }
         let rows = controller.discoveredMugs.map {
            ScanRow(
               id: $0.id,
               name: $0.localName,
               model: $0.modelInfo.displayName,
               colour: $0.modelInfo.colour.displayName,
               rssi: $0.rssi,
               isPaired: $0.isPaired
            )
         }
         return encodeJsonOutput(rows)
      }

      if controller.discoveredMugs.isEmpty {
         return Output(exitCode: 0, stdout: "No Ember mugs found.\n", stderr: "")
      }
      var lines: [String] = []
      for mug in controller.discoveredMugs {
         let rssiText = mug.rssi.map { "\($0) dBm" } ?? "n/a"
         lines.append("\(mug.localName)\t\(mug.id)\t\(mug.modelInfo.displayName)\tRSSI: \(rssiText)")
      }
      return Output(exitCode: 0, stdout: lines.joined(separator: "\n") + "\n", stderr: "")
   }

   private func handleStatus(controller: EmberMugController, json: Bool, includeIdentifiers: Bool) -> Output {
      if json {
         return Output(
            exitCode: 0,
            stdout: controller.exportRedactedDiagnosticsJSON(includeIdentifiers: includeIdentifiers) + "\n",
            stderr: ""
         )
      }
      let lines = [
         "Mug: \(controller.consistentMugName) (\(controller.modelInfo.displayName))",
         "Current: \(controller.currentTempDisplay)",
         "Target: \(controller.targetTempDisplay)",
         "State: \(controller.liquidSummaryDisplay)",
         "Heater: \(controller.heaterStatusDisplay)",
         "Battery: \(controller.batteryDisplay)",
         "LED: \(controller.ledColor.hex)",
         "Firmware: \(controller.firmwareDisplay)"
      ]
      return Output(exitCode: 0, stdout: lines.joined(separator: "\n") + "\n", stderr: "")
   }

   private func handleSetTemp(controller: EmberMugController, args: [String]) async -> Output {
      guard let rawValue = args.first else {
         return Output(exitCode: 2, stdout: "", stderr: "Usage: perfectcup set-temp <value> [C|F]\n")
      }
      var numericPart = rawValue.trimmingCharacters(in: .whitespacesAndNewlines)
      var unitArg = args.count > 1 ? args[1].trimmingCharacters(in: .whitespacesAndNewlines).uppercased() : nil
      if unitArg == nil {
         if numericPart.uppercased().hasSuffix("F") {
            unitArg = "F"
            numericPart.removeLast()
         } else if numericPart.uppercased().hasSuffix("C") {
            unitArg = "C"
            numericPart.removeLast()
         }
      }
      guard let value = Double(numericPart) else {
         return Output(exitCode: 2, stdout: "", stderr: "Invalid temperature '\(rawValue)'.\n")
      }
      let effectiveUnit: EmberTemperatureUnit
      if let unitArg {
         switch unitArg {
         case "C": effectiveUnit = .celsius
         case "F": effectiveUnit = .fahrenheit
         default:
            return Output(exitCode: 2, stdout: "", stderr: "Invalid unit '\(unitArg)'. Expected C or F.\n")
         }
      } else {
         effectiveUnit = controller.temperatureUnit
      }

      let celsius = value == 0 ? 0.0 : (effectiveUnit == .fahrenheit ? EmberProtocolCodec.fahrenheitToCelsius(value) : value)
      let rounded = (celsius * 100.0).rounded() / 100.0
      let res = await controller.setTargetTemperatureWithResult(rounded)
      return formatCommandResult(res, successMessage: "Target set to \(controller.targetTempDisplay).")
   }

   private func handleStepTemp(controller: EmberMugController, args: [String]) async -> Output {
      guard let rawSteps = args.first, let steps = Int(rawSteps), steps != 0 else {
         return Output(exitCode: 2, stdout: "", stderr: "Usage: perfectcup step-temp <+N|-N> (non-zero integer steps)\n")
      }
      let next = MugDashboardState.stepTargetCelsius(
         from: controller.targetTempCelsius,
         steps: steps,
         unit: controller.temperatureUnit
      )
      let res = await controller.setTargetTemperatureWithResult(next)
      return formatCommandResult(res, successMessage: "Target stepped to \(controller.targetTempDisplay).")
   }

   private func handlePresets(json: Bool) -> Output {
      let settings = settingsStore.load()
      if json {
         return encodeJsonOutput(settings.presets)
      }
      let lines = settings.presets.map { preset in
         let c = EmberProtocolCodec.formatTemperature(preset.temperatureCelsius, unit: .celsius)
         let f = EmberProtocolCodec.formatTemperature(preset.temperatureCelsius, unit: .fahrenheit)
         return "\(preset.name)\t\(c) / \(f)"
      }
      return Output(exitCode: 0, stdout: lines.joined(separator: "\n") + "\n", stderr: "")
   }

   private func handleApplyPreset(controller: EmberMugController, args: [String]) async -> Output {
      guard let name = args.first?.trimmingCharacters(in: .whitespacesAndNewlines), !name.isEmpty else {
         return Output(exitCode: 2, stdout: "", stderr: "Usage: perfectcup apply-preset <name>\n")
      }
      guard let preset = controller.settings.presets.first(where: { $0.name.localizedCaseInsensitiveCompare(name) == .orderedSame }) else {
         let available = controller.settings.presets.map(\.name).joined(separator: ", ")
         return Output(exitCode: 2, stdout: "", stderr: "Unknown preset '\(name)'. Available: \(available)\n")
      }
      let res = await controller.setTargetTemperatureWithResult(preset.temperatureCelsius)
      return formatCommandResult(res, successMessage: "Applied preset '\(preset.name)' (\(controller.targetTempDisplay)).")
   }

   private func handleSetUnit(controller: EmberMugController, args: [String]) async -> Output {
      guard let raw = args.first?.trimmingCharacters(in: .whitespacesAndNewlines).uppercased() else {
         return Output(exitCode: 2, stdout: "", stderr: "Usage: perfectcup set-unit <C|F>\n")
      }
      let unit: EmberTemperatureUnit
      switch raw {
      case "C", "CELSIUS": unit = .celsius
      case "F", "FAHRENHEIT": unit = .fahrenheit
      default:
         return Output(exitCode: 2, stdout: "", stderr: "Invalid unit '\(raw)'. Expected C or F.\n")
      }
      let res = await controller.setTemperatureUnitWithResult(unit)
      return formatCommandResult(res, successMessage: "Unit set to \(unit.symbol).")
   }

   private func handleSetLed(controller: EmberMugController, args: [String]) async -> Output {
      guard let raw = args.first, let color = EmberLedColor.parseHex(raw) else {
         return Output(exitCode: 2, stdout: "", stderr: "Usage: perfectcup set-led <#RRGGBB>\n")
      }
      let res = await controller.setLedColorWithResult(color)
      return formatCommandResult(res, successMessage: "LED colour set to \(color.hex).")
   }

   private func handleRename(controller: EmberMugController, args: [String]) async -> Output {
      let name = args.joined(separator: " ")
      guard EmberProtocolCodec.isValidMugName(name) else {
         return Output(exitCode: 2, stdout: "", stderr: "Invalid mug name. Must be 1–16 allowed ASCII characters.\n")
      }
      let res = await controller.setMugNameWithResult(name)
      return formatCommandResult(res, successMessage: "Mug renamed to \(name).")
   }

   private func handleSetVolume(controller: EmberMugController, args: [String]) async -> Output {
      guard let raw = args.first?.trimmingCharacters(in: .whitespacesAndNewlines).lowercased() else {
         return Output(exitCode: 2, stdout: "", stderr: "Usage: perfectcup set-volume <low|medium|high>\n")
      }
      let level: EmberVolumeLevel
      switch raw {
      case "low", "0": level = .low
      case "medium", "med", "1": level = .medium
      case "high", "2": level = .high
      default:
         return Output(exitCode: 2, stdout: "", stderr: "Invalid volume '\(raw)'. Expected low, medium, or high.\n")
      }
      let res = await controller.setVolumeLevelWithResult(level)
      return formatCommandResult(res, successMessage: "Volume set to \(level.displayName).")
   }

   private func handleReadRaw(controller: EmberMugController, args: [String]) async -> Output {
      guard let selector = args.first, let uuid = resolveCharacteristicUuid(selector) else {
         return Output(exitCode: 2, stdout: "", stderr: "Usage: perfectcup read-raw <uuid-or-name>\n")
      }
      guard let data = await controller.readRawCharacteristic(uuid: uuid) else {
         return Output(exitCode: 1, stdout: "", stderr: "Characteristic \(uuid) unavailable or unreadable.\n")
      }
      let name = EmberUuids.characteristicName(for: uuid)
      let hex = EmberUuids.isSensitive(uuid) ? "[REDACTED]" : EmberProtocolCodec.formatHex(data)
      let decoded = EmberProtocolCodec.describeCharacteristicValue(uuid: uuid, data: data, unit: controller.temperatureUnit)
      return Output(exitCode: 0, stdout: "\(name) (\(uuid))\nHex: \(hex)\nDecoded: \(decoded)\n", stderr: "")
   }

   private func handleWriteRaw(controller: EmberMugController, args: [String]) async -> Output {
      guard args.count >= 2, let uuid = resolveCharacteristicUuid(args[0]) else {
         return Output(exitCode: 2, stdout: "", stderr: "Usage: perfectcup write-raw <uuid-or-name> <hex-bytes>\n")
      }
      let hex = args.dropFirst().joined(separator: " ")
      let ok = await controller.writeRawHex(uuid: uuid, hexText: hex)
      if !ok {
         return Output(exitCode: 1, stdout: "", stderr: "\(controller.statusMessage)\n")
      }
      let name = EmberUuids.characteristicName(for: uuid)
      return Output(exitCode: 0, stdout: "Wrote raw payload to \(name) (\(uuid)).\n", stderr: "")
   }

   private func handleBatteryHistory(controller: EmberMugController, json: Bool) -> Output {
      let summary = controller.batteryEndurance
      let trials = controller.batteryEnduranceTrials
      if json {
         struct Payload: Encodable {
            let hardwareHealthStatus: String
            let totalTrials: Int
            let calibratedTrials: Int
            let passiveTrials: Int
            let baselineMinutes: Double?
            let latestMinutes: Double?
            let enduranceIndexPercent: Int?
            let headline: String
            let detail: String
            let trials: [BatteryEnduranceTrial]
         }
         return encodeJsonOutput(Payload(
            hardwareHealthStatus: summary.hardwareHealthStatus,
            totalTrials: summary.totalTrials,
            calibratedTrials: summary.calibratedTrials,
            passiveTrials: summary.passiveTrials,
            baselineMinutes: summary.baselineMinutes,
            latestMinutes: summary.latestMinutes,
            enduranceIndexPercent: summary.enduranceIndexPercent,
            headline: summary.headline,
            detail: summary.detail,
            trials: trials
         ))
      }
      var lines = [
         "Hardware Battery Health: \(summary.hardwareHealthStatus)",
         "Summary: \(summary.headline)",
         summary.detail
      ]
      for trial in trials {
         lines.append("- \(trial.kind.rawValue): \(trial.durationMinutes) min (\(trial.startBatteryPercent)% -> \(trial.endBatteryPercent)%)")
      }
      return Output(exitCode: 0, stdout: lines.joined(separator: "\n") + "\n", stderr: "")
   }

   private func handleBatteryTest(controller: EmberMugController, reset: Bool) -> Output {
      if reset {
         controller.resetBatteryEnduranceHistory()
         return Output(exitCode: 0, stdout: "\(controller.statusMessage)\n", stderr: "")
      }
      return Output(
         exitCode: 0,
         stdout: "State: \(controller.guidedCalibrationState.rawValue)\n\(controller.guidedCalibrationMessage)\n",
         stderr: ""
      )
   }

   private func handleSettings(updates: [String: String], json: Bool) -> Output {
      var settings = settingsStore.load()
      if !updates.isEmpty {
         for (key, value) in updates {
            switch key {
            case "--auto-reconnect":
               guard let boolVal = parseBool(value) else {
                  return Output(exitCode: 2, stdout: "", stderr: "Invalid boolean for \(key): '\(value)'.\n")
               }
               settings.autoReconnect = boolVal
            case "--notifications":
               guard let boolVal = parseBool(value) else {
                  return Output(exitCode: 2, stdout: "", stderr: "Invalid boolean for \(key): '\(value)'.\n")
               }
               settings.notificationsEnabled = boolVal
            case "--notify-target":
               guard let boolVal = parseBool(value) else {
                  return Output(exitCode: 2, stdout: "", stderr: "Invalid boolean for \(key): '\(value)'.\n")
               }
               settings.notifyOnTargetReached = boolVal
            case "--low-battery":
               guard let intVal = Int(value), AppSettings.allowedLowBatteryThresholds.contains(intVal) else {
                  return Output(exitCode: 2, stdout: "", stderr: "Invalid --low-battery '\(value)'. Allowed: 0, 5, 10, 15, 20.\n")
               }
               settings.lowBatteryAlertThreshold = intVal
            case "--poll-interval":
               guard let intVal = Int(value), intVal >= AppSettings.minPollIntervalSeconds, intVal <= AppSettings.maxPollIntervalSeconds else {
                  return Output(exitCode: 2, stdout: "", stderr: "Invalid --poll-interval '\(value)'. Allowed: \(AppSettings.minPollIntervalSeconds)...\(AppSettings.maxPollIntervalSeconds).\n")
               }
               settings.pollIntervalSeconds = intVal
            default:
               break
            }
         }
         guard settingsStore.save(settings) else {
            return Output(exitCode: 1, stdout: "", stderr: "Failed to save settings.\n")
         }
      }

      if json {
         return encodeJsonOutput(settings)
      }
      let lines = [
         "Auto-reconnect: \(settings.autoReconnect)",
         "Notifications: \(settings.notificationsEnabled)",
         "Notify on target reached: \(settings.notifyOnTargetReached)",
         "Low battery threshold: \(settings.lowBatteryAlertThreshold)%",
         "Poll interval: \(settings.pollIntervalSeconds)s",
         "Presets: \(settings.presets.map(\.name).joined(separator: ", "))"
      ]
      return Output(exitCode: 0, stdout: lines.joined(separator: "\n") + "\n", stderr: "")
   }

   // MARK: - Helpers

   private func resolveCharacteristicUuid(_ input: String) -> String? {
      let trimmed = input.trimmingCharacters(in: .whitespacesAndNewlines)
      guard !trimmed.isEmpty else { return nil }
      if UUID(uuidString: trimmed) != nil {
         return trimmed.lowercased()
      }
      let normalized = trimmed.lowercased().replacingOccurrences(of: "-", with: "").replacingOccurrences(of: "_", with: "").replacingOccurrences(of: " ", with: "")
      for kind in EmberCharacteristicKind.allCases {
         let uuid = EmberUuids.forCharacteristic(kind)
         let nameNorm = EmberUuids.characteristicName(for: uuid).lowercased().replacingOccurrences(of: " ", with: "")
         let enumNorm = "\(kind)".lowercased()
         if normalized == nameNorm || normalized == enumNorm {
            return uuid
         }
      }
      return nil
   }

   private func parseBool(_ raw: String) -> Bool? {
      switch raw.trimmingCharacters(in: .whitespacesAndNewlines).lowercased() {
      case "true", "1", "yes", "on": return true
      case "false", "0", "no", "off": return false
      default: return nil
      }
   }

   private func formatCommandResult(_ result: MugCommandResult, successMessage: String) -> Output {
      if result.succeeded {
         return Output(exitCode: 0, stdout: "\(successMessage)\n", stderr: "")
      }
      return Output(exitCode: 1, stdout: "", stderr: "\(result.errorMessage ?? "Command failed.")\n")
   }

   private func encodeJsonOutput<T: Encodable>(_ value: T) -> Output {
      let encoder = JSONEncoder()
      encoder.outputFormatting = [.prettyPrinted, .sortedKeys]
      guard let data = try? encoder.encode(value), let text = String(data: data, encoding: .utf8) else {
         return Output(exitCode: 1, stdout: "", stderr: "Failed to encode JSON output.\n")
      }
      return Output(exitCode: 0, stdout: text + "\n", stderr: "")
   }

   public static let usageText: String = """
   PerfectCup CLI (\(cliVersion)) — Control your Ember Bluetooth LE smart mug from macOS

   USAGE:
     perfectcup <command> [arguments] [options]

   COMMANDS:
     scan                      Discover nearby or connected Ember mugs
     status                    Show live mug telemetry (use --json for redacted snapshot)
     set-temp <value> [C|F]    Set target temperature (0 turns heater off)
     step-temp <+N|-N>         Step target temperature up/down in current unit
     heater-off                Turn the mug heater off
     heater-on                 Resume heating to the last active target
     presets                   List configured drink presets
     apply-preset <name>       Apply a saved drink preset (e.g. Coffee, Latte, Tea)
     set-unit <C|F>            Switch display temperature unit on the mug
     set-led <#RRGGBB>         Set LED indicator color
     rename <name>             Rename the mug (1–16 allowed ASCII characters)
     set-volume <low|med|high> Set Travel Mug volume level
     sync-clock                Synchronize mug date, time, and timezone
     claim-udsk [token]        Claim mug authentication (UDSK; never logged)
     read-raw <uuid|name>      Read a GATT characteristic (DSK/UDSK redacted)
     write-raw <uuid|name> <h> Write raw hex bytes to a GATT characteristic
     battery-history           Show saved battery endurance summary and trials
     battery-test [--reset]    Show guided calibration status or clear mug history
     settings [flags]          View or update saved preferences

   OPTIONS:
     --simulated               Use deterministic in-memory Demo Mug (no BLE required)
     --device <id|name>        Select a specific mug when multiple mugs are visible
     --json                    Emit machine-readable JSON output
     --include-identifiers     Include mug name/ID/serial in status --json (DSK/UDSK stay redacted)
     --auto-reconnect <bool>   Update auto-reconnect preference (with settings)
     --notifications <bool>    Enable/disable alerts (with settings)
     --notify-target <bool>    Alert on target temperature reached (with settings)
     --low-battery <0..20>     Low battery threshold: 0, 5, 10, 15, 20 (with settings)
     --poll-interval <5..300>  Telemetry poll interval in seconds (with settings)
     -v, --version             Print CLI version
     -h, --help                Show this help text
   """
}

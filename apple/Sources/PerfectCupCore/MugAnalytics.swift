// Copyright (c) 2026 James Maes (KofTwentyTwo)
// SPDX-License-Identifier: MIT

import Foundation

public enum MugAlertKind: String, Sendable, Codable, Equatable {
   case targetTemperatureReached
   case lowBattery
}

public struct MugAlert: Identifiable, Sendable, Equatable {
   public let id: UUID
   public let kind: MugAlertKind
   public let title: String
   public let message: String

   public init(id: UUID = UUID(), kind: MugAlertKind, title: String, message: String) {
      self.id = id
      self.kind = kind
      self.title = title
      self.message = message
   }
}

public final class MugAlertEvaluator {
   private var previousLiquidState: EmberLiquidState = .unknown

   public init() {}

   public func reset() {
      previousLiquidState = .unknown
   }

   public func evaluate(
      settings: inout AppSettings,
      mugName: String,
      liquidState: EmberLiquidState,
      targetTempCelsius: Double?,
      unit: EmberTemperatureUnit,
      battery: EmberBatteryInfo?,
      deviceId: String = ""
   ) -> [MugAlert] {
      var alerts: [MugAlert] = []
      let trimmed = mugName.trimmingCharacters(in: .whitespacesAndNewlines)
      let label = trimmed.isEmpty ? "Ember Mug" : trimmed

      let enteredTarget = liquidState == .targetTemperature
         && (previousLiquidState == .heating || previousLiquidState == .cooling)
      if settings.notificationsEnabled && settings.notifyOnTargetReached && enteredTarget {
         let tempText: String
         if let target = targetTempCelsius, target > 0 {
            tempText = EmberProtocolCodec.formatTemperature(target, unit: unit, includeDecimal: false)
         } else {
            tempText = "your target temperature"
         }
         alerts.append(MugAlert(
            kind: .targetTemperatureReached,
            title: "\(label) is ready",
            message: "Your drink has reached \(tempText)."
         ))
      }

      let threshold = settings.lowBatteryAlertThreshold
      if threshold > 0, let info = battery {
         if info.percent > threshold + 2 {
            settings.lowBatteryWarnings.remove(deviceId)
         } else if settings.notificationsEnabled && !info.onChargingBase && info.percent <= threshold {
            let inserted = settings.lowBatteryWarnings.insert(deviceId).inserted
            if inserted {
               alerts.append(MugAlert(
                  kind: .lowBattery,
                  title: "\(label) battery low",
                  message: "Battery is at \(info.percent)%. Place your mug on its charging coaster."
               ))
            }
         }
      }

      previousLiquidState = liquidState
      return alerts
   }
}

public struct MugTelemetrySample: Identifiable, Sendable, Codable, Equatable {
   public let id: UUID
   public let timestampUtc: Date
   public let currentTempCelsius: Double?
   public let targetTempCelsius: Double?
   public let batteryPercent: Int?
   public let liquidState: EmberLiquidState

   public init(
      id: UUID = UUID(),
      timestampUtc: Date,
      currentTempCelsius: Double?,
      targetTempCelsius: Double?,
      batteryPercent: Int?,
      liquidState: EmberLiquidState
   ) {
      self.id = id
      self.timestampUtc = timestampUtc
      self.currentTempCelsius = currentTempCelsius
      self.targetTempCelsius = targetTempCelsius
      self.batteryPercent = batteryPercent
      self.liquidState = liquidState
   }
}

public enum BatteryEnduranceTrialKind: String, Sendable, Codable, Equatable {
   case passiveObserved
   case guidedCalibration
}

public enum GuidedCalibrationState: String, Sendable, Codable, Equatable {
   case idle
   case waitingForPrep
   case running
   case completed
   case cancelled
   case invalidated
}

public struct BatteryEnduranceTrial: Identifiable, Sendable, Codable, Equatable {
   public var id: UUID
   public var mugKey: String
   public var mugName: String
   public var kind: BatteryEnduranceTrialKind
   public var startedUtc: Date
   public var endedUtc: Date
   public var durationMinutes: Double
   public var targetTempCelsius: Double
   public var startBatteryPercent: Int
   public var endBatteryPercent: Int
   public var peakBatteryTempCelsius: Double?

   public init(
      id: UUID = UUID(),
      mugKey: String,
      mugName: String,
      kind: BatteryEnduranceTrialKind,
      startedUtc: Date,
      endedUtc: Date,
      durationMinutes: Double,
      targetTempCelsius: Double,
      startBatteryPercent: Int,
      endBatteryPercent: Int,
      peakBatteryTempCelsius: Double?
   ) {
      self.id = id
      self.mugKey = mugKey
      self.mugName = mugName
      self.kind = kind
      self.startedUtc = startedUtc
      self.endedUtc = endedUtc
      self.durationMinutes = durationMinutes
      self.targetTempCelsius = targetTempCelsius
      self.startBatteryPercent = startBatteryPercent
      self.endBatteryPercent = endBatteryPercent
      self.peakBatteryTempCelsius = peakBatteryTempCelsius
   }
}

public struct BatteryEnduranceSummary: Sendable, Equatable {
   public let mugKey: String
   public let hardwareHealthStatus: String
   public let totalTrials: Int
   public let calibratedTrials: Int
   public let passiveTrials: Int
   public let baselineMinutes: Double?
   public let latestMinutes: Double?
   public let minMinutes: Double?
   public let maxMinutes: Double?
   public let enduranceIndexPercent: Int?
   public let headline: String
   public let detail: String
}

public struct BatteryEnduranceStore: Sendable {
   public let fileURL: URL

   public init(fileURL: URL? = nil) {
      if let fileURL {
         self.fileURL = fileURL
      } else {
         let base = FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask).first
            ?? FileManager.default.temporaryDirectory
         self.fileURL = base
            .appendingPathComponent("PerfectCup", isDirectory: true)
            .appendingPathComponent("battery-endurance.json")
      }
   }

   public func load() -> [BatteryEnduranceTrial] {
      guard let data = try? Data(contentsOf: fileURL),
            let decoded = try? JSONDecoder().decode([BatteryEnduranceTrial].self, from: data)
      else {
         return []
      }
      return decoded
   }

   @discardableResult
   public func save(_ trials: [BatteryEnduranceTrial]) -> Bool {
      do {
         try FileManager.default.createDirectory(at: fileURL.deletingLastPathComponent(), withIntermediateDirectories: true)
         let data = try JSONEncoder().encode(trials)
         try data.write(to: fileURL, options: .atomic)
         return true
      } catch {
         return false
      }
   }
}

public final class BatteryEnduranceTracker {
   public static let hardwareHealthNotReported = "Not reported by mug"
   public static let minBaselineTrials = 3
   public static let calibrationTargetCelsius = 57.2
   public static let calibrationCutoffBatteryPercent = 5
   public static let minStartBatteryPercent = 90
   public static let passiveCutoffBatteryPercent = 15
   public static let minPassiveDrainPercent = 25
   public static let minPassiveDurationMinutes = 10.0
   public static let maxSampleGapMinutes = 5.0
   public static let maxRefillTempDropCelsius = 4.0

   private struct ActiveSession {
      let mugKey: String
      let kind: BatteryEnduranceTrialKind
      let startedUtc: Date
      var lastSampleUtc: Date
      let targetTempCelsius: Double
      let startBatteryPercent: Int
      var lastBatteryPercent: Int
      var lastTempCelsius: Double?
      var peakBatteryTempCelsius: Double?
   }

   private let store: BatteryEnduranceStore
   private var trials: [BatteryEnduranceTrial]
   private var activeSession: ActiveSession?
   private var guidedMugKey = ""
   private var guidedTargetCelsius = BatteryEnduranceTracker.calibrationTargetCelsius

   public private(set) var guidedState: GuidedCalibrationState = .idle
   public private(set) var guidedStatusMessage = "Ready. Charge to at least 90%, fill with liquid, lift off the coaster, and start a calibration run."

   public var isRecordingSession: Bool { activeSession != nil }

   public init(store: BatteryEnduranceStore = BatteryEnduranceStore()) {
      self.store = store
      self.trials = store.load()
   }

   public func trials(for mugKey: String) -> [BatteryEnduranceTrial] {
      guard !mugKey.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty else { return [] }
      return trials.filter { $0.mugKey.caseInsensitiveCompare(mugKey) == .orderedSame }
   }

   public func buildSummary(for mugKey: String) -> BatteryEnduranceSummary {
      let matching = trials(for: mugKey)
      let calibrated = matching.filter { $0.kind == .guidedCalibration }.count
      let passive = matching.count - calibrated

      if matching.isEmpty {
         return BatteryEnduranceSummary(
            mugKey: mugKey,
            hardwareHealthStatus: Self.hardwareHealthNotReported,
            totalTrials: 0,
            calibratedTrials: 0,
            passiveTrials: 0,
            baselineMinutes: nil,
            latestMinutes: nil,
            minMinutes: nil,
            maxMinutes: nil,
            enduranceIndexPercent: nil,
            headline: "Collecting baseline (0/\(Self.minBaselineTrials) runs)",
            detail: "Complete \(Self.minBaselineTrials) uninterrupted off-coaster heating runs (or run a Guided Calibration Test) to establish your personal baseline."
         )
      }

      let latest = (matching.last!.durationMinutes * 10.0).rounded() / 10.0
      let minVal = ((matching.map(\.durationMinutes).min() ?? latest) * 10.0).rounded() / 10.0
      let maxVal = ((matching.map(\.durationMinutes).max() ?? latest) * 10.0).rounded() / 10.0

      if matching.count < Self.minBaselineTrials {
         return BatteryEnduranceSummary(
            mugKey: mugKey,
            hardwareHealthStatus: Self.hardwareHealthNotReported,
            totalTrials: matching.count,
            calibratedTrials: calibrated,
            passiveTrials: passive,
            baselineMinutes: nil,
            latestMinutes: latest,
            minMinutes: minVal,
            maxMinutes: maxVal,
            enduranceIndexPercent: nil,
            headline: String(format: "Collecting baseline (%d/%d runs · last %.1f min)", matching.count, Self.minBaselineTrials, latest),
            detail: String(format: "Range: %.1f–%.1f min · %d run(s) (%d calibrated, %d observed). Need %d more for personal baseline.", minVal, maxVal, matching.count, calibrated, passive, Self.minBaselineTrials - matching.count)
         )
      }

      let baselineSource = calibrated >= Self.minBaselineTrials
         ? Array(matching.filter { $0.kind == .guidedCalibration }.prefix(Self.minBaselineTrials))
         : Array(matching.prefix(Self.minBaselineTrials))
      let baseline = (Self.median(baselineSource.map(\.durationMinutes)) * 10.0).rounded() / 10.0
      let indexPercent = min(max(Int(((latest / baseline) * 100.0).rounded()), 1), 200)
      let deltaPercent = Int((((latest - baseline) / baseline) * 100.0).rounded())
      let deltaText = deltaPercent > 0 ? "+\(deltaPercent)% vs. baseline" : (deltaPercent < 0 ? "\(deltaPercent)% vs. baseline" : "at baseline")

      return BatteryEnduranceSummary(
         mugKey: mugKey,
         hardwareHealthStatus: Self.hardwareHealthNotReported,
         totalTrials: matching.count,
         calibratedTrials: calibrated,
         passiveTrials: passive,
         baselineMinutes: baseline,
         latestMinutes: latest,
         minMinutes: minVal,
         maxMinutes: maxVal,
         enduranceIndexPercent: indexPercent,
         headline: String(format: "%.1f min · %d%% of %.1f min baseline", latest, indexPercent, baseline),
         detail: String(format: "Estimated endurance (%@) · Range: %.1f–%.1f min · %d runs (%d calibrated, %d observed).", deltaText, minVal, maxVal, matching.count, calibrated, passive)
      )
   }

   public func startGuidedCalibration(mugKey: String, mugName: String, targetTempCelsius: Double = calibrationTargetCelsius) {
      activeSession = nil
      guidedMugKey = mugKey
      let effectiveName = mugName.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty ? "Ember Mug" : mugName
      guidedTargetCelsius = min(max(targetTempCelsius, TemperaturePreset.minCelsius), TemperaturePreset.maxCelsius)
      guidedState = .waitingForPrep
      guidedStatusMessage = String(
         format: "Guided test armed for %@ (target %.1f °C). Charge to at least %d%%, fill with liquid, and lift off the coaster to begin.",
         effectiveName,
         guidedTargetCelsius,
         Self.minStartBatteryPercent
      )
   }

   public func cancelGuidedCalibration() {
      if activeSession?.kind == .guidedCalibration {
         activeSession = nil
      }
      guidedState = .cancelled
      guidedStatusMessage = "Guided calibration test cancelled."
   }

   public func handleDisconnect() {
      if guidedState == .running || guidedState == .waitingForPrep {
         guidedState = .invalidated
         guidedStatusMessage = "Guided calibration invalidated: mug disconnected before cutoff."
      }
      activeSession = nil
   }

   @discardableResult
   public func observe(
      mugKey: String,
      mugName: String,
      timestampUtc: Date,
      currentTempCelsius: Double?,
      targetTempCelsius: Double?,
      liquidState: EmberLiquidState,
      battery: EmberBatteryInfo?
   ) -> BatteryEnduranceTrial? {
      guard !mugKey.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty, let battery else {
         return nil
      }

      let effectiveName = mugName.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty ? "Ember Mug" : mugName
      var hasLiquid = liquidState == .heating || liquidState == .cooling || liquidState == .targetTemperature
      let heaterActive = (targetTempCelsius ?? 0) > 0

      if var session = activeSession {
         if session.kind == .guidedCalibration && heaterActive && targetTempCelsius != guidedTargetCelsius {
            invalidateActiveSession(reason: "target temperature changed")
            return nil
         }
         if !heaterActive && liquidState == .warmNoTempControl {
            hasLiquid = true
         }
         let gapMinutes = timestampUtc.timeIntervalSince(session.lastSampleUtc) / 60.0
         if session.mugKey.caseInsensitiveCompare(mugKey) != .orderedSame {
            invalidateActiveSession(reason: "switched to a different mug")
            return nil
         }
         if gapMinutes < 0 || gapMinutes > Self.maxSampleGapMinutes {
            invalidateActiveSession(reason: "telemetry gap exceeded 5 minutes")
            return nil
         }
         if battery.onChargingBase {
            invalidateActiveSession(reason: "mug was placed on the coaster")
            return nil
         }
         if !hasLiquid {
            invalidateActiveSession(reason: "mug became empty")
            return nil
         }
         if let prev = session.lastTempCelsius, let now = currentTempCelsius,
            (prev - now) >= Self.maxRefillTempDropCelsius && battery.percent >= session.lastBatteryPercent
         {
            invalidateActiveSession(reason: "cold liquid refill detected")
            return nil
         }

         if let batTemp = battery.temperatureCelsius {
            session.peakBatteryTempCelsius = max(session.peakBatteryTempCelsius ?? batTemp, batTemp)
         }
         session.lastSampleUtc = timestampUtc
         session.lastBatteryPercent = battery.percent
         session.lastTempCelsius = currentTempCelsius
         activeSession = session

         let elapsedMinutes = timestampUtc.timeIntervalSince(session.startedUtc) / 60.0
         let drainedPercent = session.startBatteryPercent - battery.percent

         if session.kind == .guidedCalibration {
            if battery.percent <= Self.calibrationCutoffBatteryPercent || (!heaterActive && battery.percent <= Self.passiveCutoffBatteryPercent) {
               return completeActiveSession(mugName: effectiveName, endedUtc: timestampUtc, endBatteryPercent: battery.percent, elapsedMinutes: elapsedMinutes)
            }
            if !heaterActive {
               invalidateActiveSession(reason: "heater was turned off early")
               return nil
            }
            guidedStatusMessage = String(format: "Calibration running: %.1f min elapsed · battery %d%% (target cutoff %d%%).", elapsedMinutes, battery.percent, Self.calibrationCutoffBatteryPercent)
            return nil
         } else {
            let meetsThresholds = drainedPercent >= Self.minPassiveDrainPercent && elapsedMinutes >= Self.minPassiveDurationMinutes
            if !heaterActive {
               if meetsThresholds {
                  return completeActiveSession(mugName: effectiveName, endedUtc: timestampUtc, endBatteryPercent: battery.percent, elapsedMinutes: elapsedMinutes)
               }
               activeSession = nil
               return nil
            }
            if battery.percent <= Self.passiveCutoffBatteryPercent && meetsThresholds {
               return completeActiveSession(mugName: effectiveName, endedUtc: timestampUtc, endBatteryPercent: battery.percent, elapsedMinutes: elapsedMinutes)
            }
            return nil
         }
      }

      if guidedState == .waitingForPrep && mugKey.caseInsensitiveCompare(guidedMugKey) == .orderedSame {
         if battery.onChargingBase {
            guidedStatusMessage = "Waiting for prep: lift mug off coaster (battery \(battery.percent)%)."
            return nil
         }
         if battery.percent < Self.minStartBatteryPercent {
            guidedStatusMessage = "Waiting for prep: charge to at least \(Self.minStartBatteryPercent)% first (currently \(battery.percent)%)."
            return nil
         }
         if !hasLiquid {
            guidedStatusMessage = "Waiting for prep: fill the mug with liquid so heating can begin."
            return nil
         }
         guard heaterActive, let target = targetTempCelsius, target == guidedTargetCelsius else {
            guidedStatusMessage = "Waiting for prep: heater is off or set to a different target temperature."
            return nil
         }
         activeSession = ActiveSession(
            mugKey: mugKey,
            kind: .guidedCalibration,
            startedUtc: timestampUtc,
            lastSampleUtc: timestampUtc,
            targetTempCelsius: target,
            startBatteryPercent: battery.percent,
            lastBatteryPercent: battery.percent,
            lastTempCelsius: currentTempCelsius,
            peakBatteryTempCelsius: battery.temperatureCelsius
         )
         guidedState = .running
         guidedStatusMessage = String(format: "Calibration running from %d%% battery at %.1f °C. Keep off coaster until %d%%.", battery.percent, target, Self.calibrationCutoffBatteryPercent)
         return nil
      }

      if !battery.onChargingBase && battery.percent >= Self.minStartBatteryPercent && hasLiquid && heaterActive,
         let target = targetTempCelsius
      {
         activeSession = ActiveSession(
            mugKey: mugKey,
            kind: .passiveObserved,
            startedUtc: timestampUtc,
            lastSampleUtc: timestampUtc,
            targetTempCelsius: target,
            startBatteryPercent: battery.percent,
            lastBatteryPercent: battery.percent,
            lastTempCelsius: currentTempCelsius,
            peakBatteryTempCelsius: battery.temperatureCelsius
         )
      }

      return nil
   }

   @discardableResult
   public func resetForMug(_ mugKey: String) -> Bool {
      guard !mugKey.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty else { return false }
      if activeSession?.mugKey.caseInsensitiveCompare(mugKey) == .orderedSame {
         activeSession = nil
      }
      if guidedMugKey.caseInsensitiveCompare(mugKey) == .orderedSame {
         cancelGuidedCalibration()
      }
      trials.removeAll { $0.mugKey.caseInsensitiveCompare(mugKey) == .orderedSame }
      return store.save(trials)
   }

   private func completeActiveSession(
      mugName: String,
      endedUtc: Date,
      endBatteryPercent: Int,
      elapsedMinutes: Double
   ) -> BatteryEnduranceTrial? {
      guard let session = activeSession else { return nil }
      activeSession = nil
      let duration = (max(elapsedMinutes, 0.1) * 10.0).rounded() / 10.0
      let trial = BatteryEnduranceTrial(
         mugKey: session.mugKey,
         mugName: mugName,
         kind: session.kind,
         startedUtc: session.startedUtc,
         endedUtc: endedUtc,
         durationMinutes: duration,
         targetTempCelsius: session.targetTempCelsius,
         startBatteryPercent: session.startBatteryPercent,
         endBatteryPercent: endBatteryPercent,
         peakBatteryTempCelsius: session.peakBatteryTempCelsius
      )
      trials.append(trial)
      guard store.save(trials) else {
         if session.kind == .guidedCalibration {
            guidedState = .invalidated
            guidedStatusMessage = "Could not save the calibration result."
         }
         return nil
      }
      if session.kind == .guidedCalibration {
         guidedState = .completed
         guidedStatusMessage = String(format: "Guided calibration complete: %.1f min (%d%% → %d%%).", duration, trial.startBatteryPercent, trial.endBatteryPercent)
      }
      return trial
   }

   private func invalidateActiveSession(reason: String) {
      if activeSession?.kind == .guidedCalibration {
         guidedState = .invalidated
         guidedStatusMessage = "Guided calibration invalidated: \(reason)."
      }
      activeSession = nil
   }

   private static func median(_ values: [Double]) -> Double {
      let sorted = values.sorted()
      let mid = sorted.count / 2
      if sorted.count % 2 == 1 {
         return sorted[mid]
      }
      return (sorted[mid - 1] + sorted[mid]) / 2.0
   }
}

public enum MugDashboardState {
   public static func consistentMugName(
      mugName: String,
      discoveredName: String?,
      modelInfo: EmberModelInfo
   ) -> String {
      let trimmedMug = mugName.trimmingCharacters(in: .whitespacesAndNewlines)
      if !trimmedMug.isEmpty { return trimmedMug }
      if let discovered = discoveredName?.trimmingCharacters(in: .whitespacesAndNewlines), !discovered.isEmpty {
         return discovered
      }
      if modelInfo.model != .unknown { return modelInfo.displayName }
      return "Ember Mug"
   }

   public static func isHeaterOn(_ targetTempCelsius: Double?) -> Bool {
      (targetTempCelsius ?? 0) > 0
   }

   public static func formatHeaterStatus(targetTempCelsius: Double?, liquidState: EmberLiquidState) -> String {
      guard let target = targetTempCelsius else { return "Unknown" }
      guard target > 0 else { return "Heater Off" }
      switch liquidState {
      case .heating: return "Heating"
      case .targetTemperature: return "Maintaining Target"
      case .cooling: return "Cooling to Target"
      case .empty: return "Standby (Empty)"
      case .filling: return "Filling"
      default: return "Heater Armed"
      }
   }

   public static func formatHeaterActionLabel(_ targetTempCelsius: Double?) -> String {
      isHeaterOn(targetTempCelsius) ? "Turn Heater Off" : "Resume Heating"
   }

   public static func targetRange(for unit: EmberTemperatureUnit) -> (min: Double, max: Double, step: Double) {
      unit == .fahrenheit
         ? (120.2, 145.4, 1.0)
         : (TemperaturePreset.minCelsius, TemperaturePreset.maxCelsius, 0.5)
   }

   public static func targetToDisplayValue(_ targetTempCelsius: Double?, unit: EmberTemperatureUnit) -> Double {
      let celsius: Double
      if let t = targetTempCelsius, t > 0 {
         celsius = min(max(t, TemperaturePreset.minCelsius), TemperaturePreset.maxCelsius)
      } else {
         celsius = TemperaturePreset.defaultCelsius
      }
      let raw = unit == .fahrenheit ? EmberProtocolCodec.celsiusToFahrenheit(celsius) : celsius
      return (raw * 10.0).rounded() / 10.0
   }

   public static func displayValueToTargetCelsius(_ displayValue: Double, unit: EmberTemperatureUnit) -> Double {
      let celsius = unit == .fahrenheit ? EmberProtocolCodec.fahrenheitToCelsius(displayValue) : displayValue
      let rounded = (celsius * 100.0).rounded() / 100.0
      return min(max(rounded, TemperaturePreset.minCelsius), TemperaturePreset.maxCelsius)
   }

   public static func stepTargetCelsius(
      from currentTargetCelsius: Double?,
      steps: Int,
      unit: EmberTemperatureUnit
   ) -> Double {
      let baseline = (currentTargetCelsius ?? 0) > 0 ? currentTargetCelsius! : TemperaturePreset.defaultCelsius
      if steps == 0 {
         return min(max((baseline * 100.0).rounded() / 100.0, TemperaturePreset.minCelsius), TemperaturePreset.maxCelsius)
      }
      let nextCelsius: Double = unit == .fahrenheit
         ? EmberProtocolCodec.fahrenheitToCelsius(targetToDisplayValue(baseline, unit: unit) + Double(steps))
         : baseline + (Double(steps) * 0.5)
      let rounded = (nextCelsius * 100.0).rounded() / 100.0
      return min(max(rounded, TemperaturePreset.minCelsius), TemperaturePreset.maxCelsius)
   }

   public static func formatLiquidSummary(percent: Int?, state: EmberLiquidState) -> String {
      if state == .empty { return "Empty (0%)" }
      if let percent {
         return "\(percent)% · \(EmberProtocolCodec.formatLiquidState(state))"
      }
      return EmberProtocolCodec.formatLiquidState(state)
   }
}

public struct TrayStatusInfo: Sendable, Equatable {
   public let isConnected: Bool
   public let badgeText: String
   public let tooltipText: String
   public let accentHex: String
   public let isHeating: Bool
   public let isAtTarget: Bool
   public let isEmpty: Bool
}

public enum TrayStatusFormatter {
   public static let disconnectedAccentHex = "#64748B"
   public static let heatingAccentHex = "#EA580C"
   public static let atTargetAccentHex = "#16A34A"
   public static let coolingAccentHex = "#0284C7"
   public static let idleAccentHex = "#9A3412"

   public static func build(
      connectionState: ConnectionState,
      mugName: String,
      currentTempCelsius: Double?,
      targetTempCelsius: Double?,
      unit: EmberTemperatureUnit,
      liquidState: EmberLiquidState,
      battery: EmberBatteryInfo?
   ) -> TrayStatusInfo {
      guard connectionState == .connected else {
         let label: String
         switch connectionState {
         case .scanning: label = "Scanning for Ember mugs..."
         case .connecting: label = "Connecting to Ember mug..."
         case .reconnecting: label = "Reconnecting to Ember mug..."
         default: label = "Disconnected"
         }
         return TrayStatusInfo(
            isConnected: false,
            badgeText: "--",
            tooltipText: "PerfectCup - \(label)",
            accentHex: disconnectedAccentHex,
            isHeating: false,
            isAtTarget: false,
            isEmpty: true
         )
      }

      let isEmpty = liquidState == .empty
      let isHeating = liquidState == .heating
      let isAtTarget = liquidState == .targetTemperature
      let badgeText: String
      if isEmpty || currentTempCelsius == nil {
         badgeText = "--"
      } else {
         let display = unit == .fahrenheit
            ? EmberProtocolCodec.celsiusToFahrenheit(currentTempCelsius!)
            : currentTempCelsius!
         badgeText = "\(Int(display.rounded(.toNearestOrAwayFromZero)))"
      }

      let accent: String
      switch liquidState {
      case .heating: accent = heatingAccentHex
      case .targetTemperature: accent = atTargetAccentHex
      case .cooling: accent = coolingAccentHex
      default: accent = idleAccentHex
      }

      let label = mugName.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty ? "Ember Mug" : mugName
      let tempPart: String
      if let current = currentTempCelsius, liquidState == .standby {
         tempPart = "\(EmberProtocolCodec.formatTemperature(current, unit: unit)) (\(EmberProtocolCodec.formatLiquidState(liquidState)))"
      } else if let current = currentTempCelsius, liquidState != .empty {
         tempPart = EmberProtocolCodec.formatTemperature(current, unit: unit)
      } else {
         tempPart = EmberProtocolCodec.formatLiquidState(liquidState)
      }
      let targetPart: String
      if let target = targetTempCelsius, target > 0 {
         targetPart = " -> \(EmberProtocolCodec.formatTemperature(target, unit: unit))"
      } else {
         targetPart = " (Heater Off)"
      }
      let batteryPart: String
      if let info = battery {
         batteryPart = " | \(info.percent)%\(info.onChargingBase ? " on coaster" : " on battery")"
      } else {
         batteryPart = ""
      }
      let tooltip = "PerfectCup - \(label): \(tempPart)\(targetPart)\(batteryPart)"
      return TrayStatusInfo(
         isConnected: true,
         badgeText: badgeText,
         tooltipText: String(tooltip.prefix(127)),
         accentHex: accent,
         isHeating: isHeating,
         isAtTarget: isAtTarget,
         isEmpty: isEmpty
      )
   }
}

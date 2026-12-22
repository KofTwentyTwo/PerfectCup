// Copyright (c) 2026 James Maes (KofTwentyTwo)
// SPDX-License-Identifier: MIT

import Foundation

public struct TemperaturePreset: Identifiable, Sendable, Codable, Equatable {
   public static let minCelsius: Double = 49.0
   public static let maxCelsius: Double = 63.0
   public static let defaultCelsius: Double = 55.0

   public var id: UUID
   public var name: String
   public var temperatureCelsius: Double
   public var symbolName: String

   public init(
      id: UUID = UUID(),
      name: String = "Coffee",
      temperatureCelsius: Double = 55.0,
      symbolName: String = "cup.and.saucer.fill"
   ) {
      self.id = id
      self.name = name
      self.temperatureCelsius = temperatureCelsius
      self.symbolName = symbolName
   }

   public mutating func sanitize() {
      let trimmed = name.trimmingCharacters(in: .whitespacesAndNewlines)
      name = trimmed.isEmpty ? "Preset" : trimmed
      let rounded = (temperatureCelsius * 10.0).rounded() / 10.0
      temperatureCelsius = min(max(rounded, Self.minCelsius), Self.maxCelsius)
      if symbolName.trimmingCharacters(in: .whitespacesAndNewlines).isEmpty {
         symbolName = "cup.and.saucer.fill"
      }
   }
}

public struct AppSettings: Sendable, Codable, Equatable {
   public static let minPollIntervalSeconds = 5
   public static let maxPollIntervalSeconds = 300
   public static let allowedLowBatteryThresholds: [Int] = [0, 5, 10, 15, 20]

   public var lastDeviceId: String = ""
   public var lastDeviceName: String = ""
   public var mugNames: [String: String] = [:]
   public var autoReconnect: Bool = true
   public var showBatteryInMenuBarWhenCharging: Bool = true
   public var notificationsEnabled: Bool = true
   public var notifyOnTargetReached: Bool = true
   public var lowBatteryAlertThreshold: Int = 15
   public var lowBatteryWarnings: Set<String> = []
   public var pollIntervalSeconds: Int = 15
   public var presets: [TemperaturePreset] = Self.defaultPresets()

   public init() {}

   public static func defaultPresets() -> [TemperaturePreset] {
      [
         TemperaturePreset(name: "Latte", temperatureCelsius: 52.0, symbolName: "mug.fill"),
         TemperaturePreset(name: "Coffee", temperatureCelsius: 55.0, symbolName: "cup.and.saucer.fill"),
         TemperaturePreset(name: "Tea", temperatureCelsius: 60.0, symbolName: "leaf.fill")
      ]
   }

   public mutating func sanitize() {
      pollIntervalSeconds = min(max(pollIntervalSeconds, Self.minPollIntervalSeconds), Self.maxPollIntervalSeconds)
      if !Self.allowedLowBatteryThresholds.contains(lowBatteryAlertThreshold) {
         lowBatteryAlertThreshold = 15
      }
      if presets.isEmpty {
         presets = Self.defaultPresets()
      } else {
         for index in presets.indices {
            presets[index].sanitize()
         }
      }
   }
}

public struct AppSettingsStore: Sendable {
   public let fileURL: URL

   public init(fileURL: URL? = nil) {
      if let fileURL {
         self.fileURL = fileURL
      } else {
         let base = FileManager.default.urls(for: .applicationSupportDirectory, in: .userDomainMask).first
            ?? FileManager.default.temporaryDirectory
         self.fileURL = base
            .appendingPathComponent("PerfectCup", isDirectory: true)
            .appendingPathComponent("settings.json")
      }
   }

   public func load() -> AppSettings {
      guard let data = try? Data(contentsOf: fileURL),
            var decoded = try? JSONDecoder().decode(AppSettings.self, from: data)
      else {
         return AppSettings()
      }
      decoded.sanitize()
      return decoded
   }

   @discardableResult
   public func save(_ settings: AppSettings) -> Bool {
      var sanitized = settings
      sanitized.sanitize()
      do {
         let dir = fileURL.deletingLastPathComponent()
         try FileManager.default.createDirectory(at: dir, withIntermediateDirectories: true)
         let encoder = JSONEncoder()
         encoder.outputFormatting = [.prettyPrinted, .sortedKeys]
         let data = try encoder.encode(sanitized)
         try data.write(to: fileURL, options: .atomic)
         return true
      } catch {
         return false
      }
   }
}

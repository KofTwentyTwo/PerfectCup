// Copyright (c) 2026 James Maes (KofTwentyTwo)
// SPDX-License-Identifier: MIT

import Foundation
import Testing
@testable import PerfectCupCliCore
@testable import PerfectCupCore

@Suite("PerfectCup macOS CLI")
struct PerfectCupCliTests {
   @MainActor
   private func makeIsolatedCli() -> (PerfectCupCliApp, URL) {
      let tempDir = FileManager.default.temporaryDirectory.appendingPathComponent("pc-cli-\(UUID().uuidString)", isDirectory: true)
      let settingsStore = AppSettingsStore(fileURL: tempDir.appendingPathComponent("settings.json"))
      let enduranceStore = BatteryEnduranceStore(fileURL: tempDir.appendingPathComponent("endurance.json"))
      let cli = PerfectCupCliApp(
         transportFactory: { _ in SimulatedEmberTransport() },
         settingsStore: settingsStore,
         enduranceStore: enduranceStore
      )
      return (cli, tempDir)
   }

   @MainActor
   @Test("Help, version, presets, and settings commands work without Bluetooth")
   func offlineCommands() async {
      let (cli, tempDir) = makeIsolatedCli()
      defer { try? FileManager.default.removeItem(at: tempDir) }

      let help = await cli.run(arguments: ["--help"])
      #expect(help.exitCode == 0)
      #expect(help.stdout.contains("PerfectCup CLI"))

      let version = await cli.run(arguments: ["--version"])
      #expect(version.exitCode == 0)
      #expect(version.stdout.contains(PerfectCupCliApp.cliVersion))

      let presets = await cli.run(arguments: ["presets", "--json"])
      #expect(presets.exitCode == 0)
      #expect(presets.stdout.contains("Coffee"))
      #expect(presets.stdout.contains("Latte"))

      let updateSettings = await cli.run(arguments: [
         "settings",
         "--auto-reconnect", "false",
         "--low-battery", "10",
         "--poll-interval", "30",
         "--json"
      ])
      #expect(updateSettings.exitCode == 0)
      #expect(updateSettings.stdout.contains("\"autoReconnect\" : false"))
      #expect(updateSettings.stdout.contains("\"lowBatteryAlertThreshold\" : 10"))
      #expect(updateSettings.stdout.contains("\"pollIntervalSeconds\" : 30"))

      let badLowBattery = await cli.run(arguments: ["settings", "--low-battery", "99"])
      #expect(badLowBattery.exitCode == 2)
   }

   @MainActor
   @Test("Full mug control parity works end-to-end against SimulatedEmberTransport")
   func simulatedControlParity() async {
      let (cli, tempDir) = makeIsolatedCli()
      defer { try? FileManager.default.removeItem(at: tempDir) }

      let scan = await cli.run(arguments: ["scan", "--simulated", "--json"])
      #expect(scan.exitCode == 0)
      #expect(scan.stdout.contains(SimulatedEmberTransport.defaultDeviceId))

      let statusSafe = await cli.run(arguments: ["status", "--simulated", "--json"])
      #expect(statusSafe.exitCode == 0)
      #expect(statusSafe.stdout.contains("[REDACTED]"))
      #expect(!statusSafe.stdout.contains("Desk Mug"))
      #expect(!statusSafe.stdout.contains("SIMULATED-UDSK"))

      let statusFull = await cli.run(arguments: ["status", "--simulated", "--json", "--include-identifiers"])
      #expect(statusFull.exitCode == 0)
      #expect(statusFull.stdout.contains("Desk Mug"))
      #expect(!statusFull.stdout.contains("SIMULATED-UDSK"))

      #expect((await cli.run(arguments: ["set-temp", "58", "C", "--simulated"])).exitCode == 0)
      #expect((await cli.run(arguments: ["step-temp", "+1", "--simulated"])).exitCode == 0)
      #expect((await cli.run(arguments: ["heater-off", "--simulated"])).exitCode == 0)
      #expect((await cli.run(arguments: ["heater-on", "--simulated"])).exitCode == 0)
      #expect((await cli.run(arguments: ["apply-preset", "Tea", "--simulated"])).exitCode == 0)
      #expect((await cli.run(arguments: ["set-unit", "C", "--simulated"])).exitCode == 0)
      #expect((await cli.run(arguments: ["set-led", "#11AAFF", "--simulated"])).exitCode == 0)
      #expect((await cli.run(arguments: ["rename", "Office Mug", "--simulated"])).exitCode == 0)
      #expect((await cli.run(arguments: ["sync-clock", "--simulated"])).exitCode == 0)
      #expect((await cli.run(arguments: ["claim-udsk", "--simulated"])).exitCode == 0)

      let readDsk = await cli.run(arguments: ["read-raw", "dsk", "--simulated"])
      #expect(readDsk.exitCode == 0)
      #expect(readDsk.stdout.contains("[REDACTED]"))
      #expect(!readDsk.stdout.contains("44 53 4B"))

      let badRawTarget = await cli.run(arguments: ["write-raw", "targetTemperature", "40 1F", "--simulated"])
      #expect(badRawTarget.exitCode == 1)

      let goodRawTarget = await cli.run(arguments: ["write-raw", "targetTemperature", "7C 15", "--simulated"])
      #expect(goodRawTarget.exitCode == 0)

      let history = await cli.run(arguments: ["battery-history", "--simulated", "--json"])
      #expect(history.exitCode == 0)
      #expect(history.stdout.contains("Not reported by mug"))

      let testReset = await cli.run(arguments: ["battery-test", "--reset", "--simulated"])
      #expect(testReset.exitCode == 0)
   }

   @MainActor
   @Test("Device selection fails cleanly when unmatched or unknown command is given")
   func deviceFilteringAndValidation() async {
      let (cli, tempDir) = makeIsolatedCli()
      defer { try? FileManager.default.removeItem(at: tempDir) }

      let missing = await cli.run(arguments: ["status", "--simulated", "--device", "DOES-NOT-EXIST"])
      #expect(missing.exitCode == 2)
      #expect(missing.stderr.contains("No discovered Ember mug matches"))

      let matched = await cli.run(arguments: ["status", "--simulated", "--device", "Ceramic"])
      #expect(matched.exitCode == 0)

      let unknownCmd = await cli.run(arguments: ["not-a-command", "--simulated"])
      #expect(unknownCmd.exitCode == 2)
   }
}

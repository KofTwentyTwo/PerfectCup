// Copyright (c) 2026 James Maes (KofTwentyTwo)
// SPDX-License-Identifier: MIT

import PerfectCupCore
import SwiftUI

public struct DevicesView: View {
   @Bindable var controller: EmberMugController
   let makeLiveTransport: @MainActor () -> any EmberBluetoothTransport

   public init(
      controller: EmberMugController,
      makeLiveTransport: @escaping @MainActor () -> any EmberBluetoothTransport
   ) {
      self.controller = controller
      self.makeLiveTransport = makeLiveTransport
   }

   public var body: some View {
      List {
         Section("Discovery & Mode") {
            HStack {
               Button {
                  Task {
                     if controller.isSimulated {
                        await controller.switchTransport(to: makeLiveTransport())
                     }
                     await controller.startScan()
                  }
               } label: {
                  Label(controller.isScanning ? "Scanning..." : "Scan Bluetooth LE", systemImage: "antenna.radiowaves.left.and.right")
               }
               .buttonStyle(.borderedProminent)
               .tint(PerfectCupTheme.brandStart)
               .disabled(controller.isScanning)

               if controller.isScanning {
                  Button("Stop") {
                     Task { await controller.stopScan() }
                  }
                  .buttonStyle(.bordered)
               }

               Spacer()

               Button {
                  Task { await controller.connectDemoMug() }
               } label: {
                  Label("Demo Mug", systemImage: "sparkles")
               }
               .buttonStyle(.bordered)
            }
            Text(controller.statusMessage)
               .font(.caption)
               .foregroundStyle(.secondary)
         }

         Section("Ember Devices") {
            if controller.discoveredMugs.isEmpty {
               Text("No mugs found yet. Hold the mug button until the LED flashes blue to pair, then scan.")
                  .font(.caption)
                  .foregroundStyle(.secondary)
            } else {
               ForEach(controller.discoveredMugs) { mug in
                  HStack {
                     VStack(alignment: .leading, spacing: 2) {
                        Text(mug.localName)
                           .font(.body.weight(.semibold))
                        Text("\(mug.modelInfo.displayName) · \(mug.modelInfo.colour.displayName)")
                           .font(.caption)
                           .foregroundStyle(.secondary)
                     }
                     Spacer()
                     if controller.isConnected && controller.connectedDeviceId == mug.id {
                        Button("Disconnect", role: .destructive) {
                           Task { await controller.disconnect() }
                        }
                        .buttonStyle(.bordered)
                     } else {
                        Button("Connect") {
                           Task { await controller.connect(deviceId: mug.id) }
                        }
                        .buttonStyle(.borderedProminent)
                        .tint(PerfectCupTheme.brandStart)
                     }
                  }
               }
            }
         }
      }
   }
}

public struct PersonalizationAndSettingsView: View {
   @Bindable var controller: EmberMugController
   @State private var editedMugName = ""
   @State private var customHex = "#E05A1E"

   public init(controller: EmberMugController) {
      self.controller = controller
   }

   public var body: some View {
      Form {
         if controller.isConnected {
            Section("Mug Personalization") {
               if controller.modelInfo.supportsLedColor {
                  VStack(alignment: .leading, spacing: 10) {
                     Text("LED Indicator Colour (\(controller.ledColor.hex))")
                        .font(.subheadline.weight(.medium))
                     LazyVGrid(columns: [GridItem(.adaptive(minimum: 42))], spacing: 10) {
                        ForEach(PerfectCupTheme.curatedLedSwatches, id: \.name) { swatch in
                           Button {
                              Task { await controller.setLedColor(swatch.color) }
                           } label: {
                              Circle()
                                 .fill(PerfectCupTheme.swiftUIColor(from: swatch.color))
                                 .frame(width: 28, height: 28)
                                 .overlay(
                                    Circle()
                                       .strokeBorder(
                                          controller.ledColor == swatch.color ? Color.primary : Color.secondary.opacity(0.3),
                                          lineWidth: controller.ledColor == swatch.color ? 3 : 1
                                       )
                                 )
                           }
                           .buttonStyle(.plain)
                           .accessibilityLabel(swatch.name)
                        }
                     }
                     HStack {
                        TextField("#RRGGBB", text: $customHex)
                           .textFieldStyle(.roundedBorder)
                        Button("Apply") {
                           if let parsed = EmberLedColor.parseHex(customHex) {
                              Task { await controller.setLedColor(parsed) }
                           }
                        }
                        .disabled(EmberLedColor.parseHex(customHex) == nil)
                     }
                  }
               }

               if controller.modelInfo.supportsName {
                  HStack {
                     TextField("Mug Name (1–16 ASCII)", text: $editedMugName)
                        .textFieldStyle(.roundedBorder)
                     Button("Save Name") {
                        Task { await controller.setMugName(editedMugName) }
                     }
                     .disabled(!EmberProtocolCodec.isValidMugName(editedMugName))
                  }
               }

               if controller.modelInfo.supportsVolumeLevel {
                  Picker("Travel Mug Volume", selection: Binding(
                     get: { controller.volumeLevel ?? .medium },
                     set: { level in Task { await controller.setVolumeLevel(level) } }
                  )) {
                     ForEach(EmberVolumeLevel.allCases, id: \.self) { level in
                        Text(level.displayName).tag(level)
                     }
                  }
               }
            }
         }

         Section("Notifications & Polling") {
            Toggle("Enable Notifications", isOn: $controller.settings.notificationsEnabled)
               .onChange(of: controller.settings.notificationsEnabled) { _, _ in controller.saveSettings() }
            Toggle("Notify when target reached", isOn: $controller.settings.notifyOnTargetReached)
               .disabled(!controller.settings.notificationsEnabled)
               .onChange(of: controller.settings.notifyOnTargetReached) { _, _ in controller.saveSettings() }
            Picker("Low battery alert", selection: $controller.settings.lowBatteryAlertThreshold) {
               Text("Off").tag(0)
               ForEach([5, 10, 15, 20], id: \.self) { pct in
                  Text("\(pct)%").tag(pct)
               }
            }
            .onChange(of: controller.settings.lowBatteryAlertThreshold) { _, _ in controller.saveSettings() }

            Stepper(
               "Poll interval: \(controller.settings.pollIntervalSeconds)s",
               value: $controller.settings.pollIntervalSeconds,
               in: AppSettings.minPollIntervalSeconds...AppSettings.maxPollIntervalSeconds,
               step: 5
            )
            .onChange(of: controller.settings.pollIntervalSeconds) { _, _ in controller.saveSettings() }
         }

         Section("Connections") {
            Toggle("Auto-reconnect to last mug", isOn: $controller.settings.autoReconnect)
               .onChange(of: controller.settings.autoReconnect) { _, _ in controller.saveSettings() }
         }
      }
      .formStyle(.grouped)
      .onAppear {
         editedMugName = controller.mugName
         customHex = controller.ledColor.hex
      }
      .onChange(of: controller.mugName) { _, newValue in editedMugName = newValue }
      .onChange(of: controller.ledColor) { _, newValue in customHex = newValue.hex }
   }
}

public struct DiagnosticsView: View {
   @Bindable var controller: EmberMugController
   @State private var exportedJson = ""
   @State private var showExportSheet = false

   public init(controller: EmberMugController) {
      self.controller = controller
   }

   public var body: some View {
      List {
         Section {
            HStack {
               Button {
                  Task { await controller.refreshAllCharacteristics() }
               } label: {
                  Label("Refresh GATT", systemImage: "arrow.clockwise")
               }
               .buttonStyle(.bordered)
               .disabled(!controller.isConnected)

               Spacer()

               Button {
                  exportedJson = controller.exportRedactedDiagnosticsJSON()
                  showExportSheet = true
               } label: {
                  Label("Export Redacted JSON", systemImage: "doc.text")
               }
               .buttonStyle(.bordered)
            }
            if controller.isConnected {
               HStack {
                  Button {
                     Task { _ = await controller.syncDateTime() }
                  } label: {
                     Label("Sync Clock", systemImage: "clock.arrow.2.circlepath")
                  }
                  .buttonStyle(.bordered)

                  Spacer()

                  Button {
                     Task { _ = await controller.claimMugUdsk() }
                  } label: {
                     Label("Claim Mug (UDSK)", systemImage: "key.fill")
                  }
                  .buttonStyle(.bordered)
               }
            }
         }

         Section("GATT Characteristics (\(controller.gattCharacteristics.count))") {
            if controller.gattCharacteristics.isEmpty {
               Text("Connect to a mug to inspect raw Bluetooth LE characteristics.")
                  .font(.caption)
                  .foregroundStyle(.secondary)
            } else {
               ForEach(controller.gattCharacteristics) { char in
                  VStack(alignment: .leading, spacing: 4) {
                     HStack {
                        Text(char.name)
                           .font(.subheadline.weight(.semibold))
                        Spacer()
                        Text(char.propertiesLabel)
                           .font(.caption2)
                           .foregroundStyle(.secondary)
                     }
                     Text(char.decodedValue)
                        .font(.caption)
                     Text("\(char.characteristicUuid) · \(char.displayHex)")
                        .font(.caption2.monospaced())
                        .foregroundStyle(.secondary)
                  }
                  .padding(.vertical, 2)
               }
            }
         }

         Section("Protocol Trace (\(controller.protocolEvents.count))") {
            ForEach(controller.protocolEvents.prefix(50)) { event in
               VStack(alignment: .leading, spacing: 2) {
                  Text(event.message)
                     .font(.caption)
                  Text("\(event.kind.rawValue.uppercased()) · \(event.timestampUtc.formatted(date: .omitted, time: .standard))")
                     .font(.caption2.monospaced())
                     .foregroundStyle(.secondary)
               }
            }
         }
      }
      .sheet(isPresented: $showExportSheet) {
         NavigationStack {
            ScrollView {
               Text(exportedJson)
                  .font(.caption.monospaced())
                  .textSelection(.enabled)
                  .frame(maxWidth: .infinity, alignment: .leading)
                  .padding()
            }
            .navigationTitle("Redacted Diagnostics")
            .toolbar {
               ToolbarItem(placement: .confirmationAction) {
                  Button("Done") { showExportSheet = false }
               }
            }
         }
         #if os(macOS)
         .frame(minWidth: 500, minHeight: 400)
         #endif
      }
   }
}

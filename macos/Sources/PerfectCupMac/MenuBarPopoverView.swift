// Copyright (c) 2026 James Maes (KofTwentyTwo)
// SPDX-License-Identifier: MIT

import AppKit
import PerfectCupCore
import PerfectCupUI
import SwiftUI

struct MenuBarPopoverView: View {
   @Bindable var controller: EmberMugController
   @Environment(\.openWindow) private var openWindow
   @State private var coordinator: TargetAdjustmentCoordinator?

   private var effectiveTargetCelsius: Double? {
      coordinator?.effectiveTargetCelsius ?? controller.targetTempCelsius
   }

   private var effectiveTargetDisplay: String {
      if let target = effectiveTargetCelsius {
         return target <= 0
            ? "Heater Off"
            : EmberProtocolCodec.formatTemperature(target, unit: controller.temperatureUnit)
      }
      return controller.targetTempDisplay
   }

   var body: some View {
      VStack(alignment: .leading, spacing: 12) {
         HStack {
            VStack(alignment: .leading, spacing: 2) {
               Text(controller.isConnected ? controller.consistentMugName : "PerfectCup")
                  .font(.headline)
               Text(controller.isConnected ? controller.heaterStatusDisplay : "Disconnected")
                  .font(.caption)
                  .foregroundStyle(.secondary)
            }
            Spacer()
            if let battery = controller.battery {
               HStack(spacing: 4) {
                  Image(systemName: battery.onChargingBase ? "battery.100percent.bolt" : "battery.75percent")
                  Text("\(battery.percent)%")
                     .font(.caption.monospacedDigit())
               }
               .foregroundStyle(.secondary)
            }
         }

         if controller.isConnected {
            HStack(spacing: 12) {
               Button {
                  ensureCoordinator().stepTarget(steps: -1, unit: controller.temperatureUnit)
               } label: {
                  Image(systemName: "minus.circle.fill")
                     .font(.title2)
               }
               .buttonStyle(.plain)
               .disabled((effectiveTargetCelsius ?? 0) <= TemperaturePreset.minCelsius)
               .accessibilityLabel("Decrease target temperature")

               Spacer()

               VStack(spacing: 2) {
                  Text(controller.liquidState == .empty ? "Empty" : controller.currentTempDisplay)
                     .font(.system(size: 32, weight: .bold, design: .rounded))
                     .monospacedDigit()
                     .foregroundStyle(PerfectCupTheme.accentColor(for: controller.liquidState, isConnected: true))
                  Text("Target: \(effectiveTargetDisplay)")
                     .font(.caption)
                     .foregroundStyle(.secondary)
               }

               Spacer()

               Button {
                  ensureCoordinator().stepTarget(steps: 1, unit: controller.temperatureUnit)
               } label: {
                  Image(systemName: "plus.circle.fill")
                     .font(.title2)
               }
               .buttonStyle(.plain)
               .disabled((effectiveTargetCelsius ?? 0) <= 0 || (effectiveTargetCelsius ?? 0) >= TemperaturePreset.maxCelsius)
               .accessibilityLabel("Increase target temperature")
            }
            .padding(.vertical, 6)

            if let errorMessage = coordinator?.lastError, !errorMessage.isEmpty {
               Text(errorMessage)
                  .font(.caption2)
                  .foregroundStyle(.red)
                  .fixedSize(horizontal: false, vertical: true)
            }

            HStack(spacing: 6) {
               ForEach(controller.settings.presets) { preset in
                  Button {
                     let active = ensureCoordinator()
                     Task { _ = await active.commitImmediateTarget(preset.temperatureCelsius) }
                  } label: {
                     VStack(spacing: 2) {
                        Text(preset.name)
                           .font(.caption2.weight(.semibold))
                        Text(EmberProtocolCodec.formatTemperature(preset.temperatureCelsius, unit: controller.temperatureUnit, includeDecimal: false))
                           .font(.caption2.monospacedDigit())
                           .foregroundStyle(.secondary)
                     }
                     .frame(maxWidth: .infinity)
                     .padding(.vertical, 6)
                  }
                  .buttonStyle(.bordered)
               }
            }

            HStack(spacing: 8) {
               Button {
                  let active = ensureCoordinator()
                  let nextTarget = (effectiveTargetCelsius ?? 0) > 0 ? 0.0 : controller.lastActiveTargetCelsius
                  Task { _ = await active.commitImmediateTarget(nextTarget) }
               } label: {
                  let isOn = (effectiveTargetCelsius ?? 0) > 0
                  Label(isOn ? "Turn Heater Off" : "Resume Heating", systemImage: isOn ? "flame.slash" : "flame.fill")
                     .frame(maxWidth: .infinity)
               }
               .buttonStyle(.bordered)

               Button {
                  let next: EmberTemperatureUnit = controller.temperatureUnit == .fahrenheit ? .celsius : .fahrenheit
                  Task { await controller.setTemperatureUnit(next) }
               } label: {
                  Text(controller.temperatureUnit.symbol)
               }
               .buttonStyle(.bordered)
            }
         } else {
            VStack(spacing: 8) {
               Button {
                  Task { await controller.startScan() }
               } label: {
                  Label(controller.isScanning ? "Scanning..." : "Scan for Ember Mug", systemImage: "antenna.radiowaves.left.and.right")
                     .frame(maxWidth: .infinity)
               }
               .buttonStyle(.borderedProminent)
               .tint(PerfectCupTheme.brandStart)
               .disabled(controller.isScanning)

               if !controller.discoveredMugs.isEmpty {
                  ForEach(controller.discoveredMugs.prefix(3)) { mug in
                     Button {
                        Task { await controller.connect(deviceId: mug.id) }
                     } label: {
                        HStack {
                           Text(mug.localName)
                              .lineLimit(1)
                           Spacer()
                           Text("Connect")
                              .font(.caption)
                              .foregroundStyle(.secondary)
                        }
                     }
                     .buttonStyle(.bordered)
                  }
               }

               Button {
                  Task { await controller.connectDemoMug() }
               } label: {
                  Label("Connect Demo Mug", systemImage: "sparkles")
                     .frame(maxWidth: .infinity)
               }
               .buttonStyle(.bordered)
            }
         }

         Divider()

         HStack {
            Button("Open Dashboard") {
               openWindow(id: "dashboard")
               NSApp.activate(ignoringOtherApps: true)
            }
            .buttonStyle(.link)
            Spacer()
            Button("Quit") {
               NSApp.terminate(nil)
            }
            .buttonStyle(.link)
         }
      }
      .padding(14)
      .frame(width: 280)
      .onAppear { syncSession() }
      .onChange(of: controller.connectionGeneration) { _, _ in syncSession() }
      .onChange(of: controller.isConnected) { _, _ in syncSession() }
      .onChange(of: controller.targetTempCelsius) { _, newValue in
         coordinator?.updateConfirmedTarget(
            newValue,
            deviceId: controller.connectedDeviceId,
            generation: controller.connectionGeneration
         )
      }
      .onDisappear {
         if let active = coordinator {
            Task { _ = await active.flush() }
         }
      }
   }

   @discardableResult
   private func ensureCoordinator() -> TargetAdjustmentCoordinator {
      if let coordinator {
         return coordinator
      }
      let created = controller.createTargetCoordinator()
      coordinator = created
      return created
   }

   private func syncSession() {
      let active = ensureCoordinator()
      if controller.isConnected && !controller.connectedDeviceId.isEmpty {
         if active.sessionDeviceId != controller.connectedDeviceId || active.sessionGeneration != controller.connectionGeneration {
            active.resetForSession(
               deviceId: controller.connectedDeviceId,
               generation: controller.connectionGeneration,
               confirmedTargetCelsius: controller.targetTempCelsius
            )
         } else {
            active.updateConfirmedTarget(
               controller.targetTempCelsius,
               deviceId: controller.connectedDeviceId,
               generation: controller.connectionGeneration
            )
         }
      } else {
         active.resetDisconnected()
      }
   }
}

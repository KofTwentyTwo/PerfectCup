// Copyright (c) 2026 James Maes (KofTwentyTwo)
// SPDX-License-Identifier: MIT

import AppKit
import PerfectCupCore
import PerfectCupUI
import SwiftUI

struct MenuBarPopoverView: View {
   @Bindable var controller: EmberMugController
   @Environment(\.openWindow) private var openWindow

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
                  adjustTarget(deltaCelsius: -0.5)
               } label: {
                  Image(systemName: "minus.circle.fill")
                     .font(.title2)
               }
               .buttonStyle(.plain)
               .accessibilityLabel("Decrease target temperature")

               Spacer()

               VStack(spacing: 2) {
                  Text(controller.liquidState == .empty ? "Empty" : controller.currentTempDisplay)
                     .font(.system(size: 32, weight: .bold, design: .rounded))
                     .monospacedDigit()
                     .foregroundStyle(PerfectCupTheme.accentColor(for: controller.liquidState, isConnected: true))
                  Text("Target: \(controller.targetTempDisplay)")
                     .font(.caption)
                     .foregroundStyle(.secondary)
               }

               Spacer()

               Button {
                  adjustTarget(deltaCelsius: 0.5)
               } label: {
                  Image(systemName: "plus.circle.fill")
                     .font(.title2)
               }
               .buttonStyle(.plain)
               .accessibilityLabel("Increase target temperature")
            }
            .padding(.vertical, 6)

            HStack(spacing: 6) {
               ForEach(controller.settings.presets) { preset in
                  Button {
                     Task { await controller.applyPreset(preset) }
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
                  Task { await controller.toggleHeater() }
               } label: {
                  Label(controller.heaterActionLabel, systemImage: controller.isHeaterOn ? "flame.slash" : "flame.fill")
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
   }

   private func adjustTarget(deltaCelsius: Double) {
      let base = (controller.targetTempCelsius ?? TemperaturePreset.defaultCelsius)
      let activeBase = base > 0 ? base : TemperaturePreset.defaultCelsius
      let clamped = min(max(((activeBase + deltaCelsius) * 2.0).rounded() / 2.0, TemperaturePreset.minCelsius), TemperaturePreset.maxCelsius)
      Task { await controller.setTargetTemperatureCelsius(clamped) }
   }
}

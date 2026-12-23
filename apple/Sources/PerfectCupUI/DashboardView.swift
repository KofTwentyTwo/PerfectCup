// Copyright (c) 2026 James Maes (KofTwentyTwo)
// SPDX-License-Identifier: MIT

import Charts
import PerfectCupCore
import SwiftUI

public struct MugDashboardView: View {
   @Bindable var controller: EmberMugController
   let onOpenDevices: (() -> Void)?
   @State private var draftTargetDisplay: Double = 131.0
   @State private var isEditingTarget = false
   @State private var hasPendingDraft = false

   public init(controller: EmberMugController, onOpenDevices: (() -> Void)? = nil) {
      self.controller = controller
      self.onOpenDevices = onOpenDevices
   }

   public var body: some View {
      ScrollView {
         VStack(alignment: .leading, spacing: 16) {
            if !controller.isConnected {
               disconnectedCard
            } else {
               temperatureHeroCard
               presetsCard
               statusGrid
               historyChartCard
               enduranceCard
            }
         }
         .padding()
      }
      .onAppear { syncDraftFromController() }
      .onChange(of: controller.connectionGeneration) { _, _ in
         hasPendingDraft = false
         syncDraftFromController()
      }
      .onChange(of: controller.targetTempCelsius) { _, _ in
         if !isEditingTarget && !hasPendingDraft { syncDraftFromController() }
      }
      .onChange(of: controller.temperatureUnit) { _, _ in
         hasPendingDraft = false
         syncDraftFromController()
      }
   }

   private var disconnectedCard: some View {
      VStack(spacing: 16) {
         Image(systemName: "mug.fill")
            .font(.system(size: 44))
            .foregroundStyle(PerfectCupTheme.brandGradient)
         Text("No Ember Mug Connected")
            .font(.title2.bold())
         Text("Turn on Bluetooth and scan for nearby mugs, or explore the full app with the Demo Mug.")
            .font(.subheadline)
            .foregroundStyle(.secondary)
            .multilineTextAlignment(.center)
            .frame(maxWidth: 380)
         ViewThatFits(in: .horizontal) {
            HStack(spacing: 12) {
               disconnectedActionButtons
            }
            VStack(spacing: 10) {
               disconnectedActionButtons
            }
         }
         if !controller.discoveredMugs.isEmpty {
            VStack(spacing: 6) {
               ForEach(controller.discoveredMugs.prefix(3)) { mug in
                  Button {
                     Task { await controller.connect(deviceId: mug.id) }
                  } label: {
                     HStack {
                        Text(mug.localName)
                           .font(.subheadline.weight(.medium))
                        Spacer()
                        Text("Connect")
                           .font(.caption)
                           .foregroundStyle(.secondary)
                     }
                     .frame(maxWidth: 320)
                  }
                  .buttonStyle(.bordered)
               }
            }
         }
         Text(controller.statusMessage)
            .font(.caption)
            .foregroundStyle(.secondary)
      }
      .frame(maxWidth: .infinity)
      .padding(28)
      .background(.regularMaterial, in: RoundedRectangle(cornerRadius: 16))
   }

   @ViewBuilder
   private var disconnectedActionButtons: some View {
      Button {
         Task {
            await controller.startScan()
            onOpenDevices?()
         }
      } label: {
         Label(controller.isScanning ? "Scanning..." : "Scan for Mugs", systemImage: "antenna.radiowaves.left.and.right")
      }
      .buttonStyle(.borderedProminent)
      .tint(PerfectCupTheme.brandStart)
      .disabled(controller.isScanning)

      Button {
         Task { await controller.connectDemoMug() }
      } label: {
         Label("Connect Demo Mug", systemImage: "sparkles")
      }
      .buttonStyle(.bordered)
   }

   private var temperatureHeroCard: some View {
      let accent = PerfectCupTheme.accentColor(for: controller.liquidState, isConnected: controller.isConnected)
      let range = MugDashboardState.targetRange(for: controller.temperatureUnit)

      return VStack(alignment: .leading, spacing: 14) {
         HStack(alignment: .firstTextBaseline) {
            VStack(alignment: .leading, spacing: 4) {
               HStack(spacing: 8) {
                  Text(controller.consistentMugName)
                     .font(.headline)
                  if controller.isSimulated {
                     Text("DEMO")
                        .font(.caption2.bold())
                        .padding(.horizontal, 6)
                        .padding(.vertical, 2)
                        .background(PerfectCupTheme.brandStart.opacity(0.2), in: Capsule())
                        .foregroundStyle(PerfectCupTheme.brandStart)
                  }
               }
               Text(controller.modelInfo.displayName)
                  .font(.caption)
                  .foregroundStyle(.secondary)
            }
            Spacer()
            Text(controller.heaterStatusDisplay)
               .font(.caption.weight(.semibold))
               .padding(.horizontal, 10)
               .padding(.vertical, 4)
               .background(accent.opacity(0.16), in: Capsule())
               .foregroundStyle(accent)
         }

         HStack(alignment: .lastTextBaseline, spacing: 16) {
            Text(controller.liquidState == .empty ? "Empty" : controller.currentTempDisplay)
               .font(.system(size: 48, weight: .bold, design: .rounded))
               .monospacedDigit()
               .foregroundStyle(accent)

            VStack(alignment: .leading, spacing: 2) {
               Text("Target: \(controller.targetTempDisplay)")
                  .font(.subheadline.weight(.medium))
               Text(controller.liquidSummaryDisplay)
                  .font(.caption)
                  .foregroundStyle(.secondary)
            }
            Spacer()
            Button {
               let nextUnit: EmberTemperatureUnit = controller.temperatureUnit == .fahrenheit ? .celsius : .fahrenheit
               Task { await controller.setTemperatureUnit(nextUnit) }
            } label: {
               Text(controller.temperatureUnit.symbol)
                  .font(.subheadline.bold())
            }
            .buttonStyle(.bordered)
            .accessibilityLabel("Switch temperature unit")
         }

         Divider()

         VStack(alignment: .leading, spacing: 8) {
            HStack {
               Text("Target Temperature")
                  .font(.subheadline.weight(.medium))
               Spacer()
               Text(String(format: "%.1f%@", draftTargetDisplay, controller.temperatureUnit.symbol))
                  .font(.subheadline.monospacedDigit().bold())
            }
            Slider(
               value: $draftTargetDisplay,
               in: range.min...range.max,
               step: range.step
            ) { editing in
               isEditingTarget = editing
               if editing {
                  hasPendingDraft = true
               }
            }
            .tint(PerfectCupTheme.brandStart)

            ViewThatFits(in: .horizontal) {
               HStack(spacing: 10) {
                  targetActionButtons
                  Spacer()
                  refreshButton
               }
               VStack(alignment: .leading, spacing: 8) {
                  HStack(spacing: 8) {
                     applyTargetButton
                     toggleHeaterButton
                  }
                  HStack(spacing: 8) {
                     if controller.isSimulated {
                        stepDemoButton
                     }
                     Spacer()
                     refreshButton
                  }
               }
            }
         }
      }
      .padding(18)
      .background(.regularMaterial, in: RoundedRectangle(cornerRadius: 16))
   }

   @ViewBuilder
   private var targetActionButtons: some View {
      applyTargetButton
      toggleHeaterButton
      if controller.isSimulated {
         stepDemoButton
      }
   }

   private var applyTargetButton: some View {
      Button {
         let targetC = MugDashboardState.displayValueToTargetCelsius(draftTargetDisplay, unit: controller.temperatureUnit)
         hasPendingDraft = false
         Task { await controller.setTargetTemperatureCelsius(targetC) }
      } label: {
         Label("Apply Target", systemImage: "checkmark.circle.fill")
      }
      .buttonStyle(.borderedProminent)
      .tint(PerfectCupTheme.brandStart)
   }

   private var toggleHeaterButton: some View {
      Button {
         hasPendingDraft = false
         Task { await controller.toggleHeater() }
      } label: {
         Label(controller.heaterActionLabel, systemImage: controller.isHeaterOn ? "flame.slash" : "flame.fill")
      }
      .buttonStyle(.bordered)
   }

   private var stepDemoButton: some View {
      Button {
         Task { await controller.simulateDemoThermalStep() }
      } label: {
         Label("Step Temp", systemImage: "forward.fill")
      }
      .buttonStyle(.bordered)
   }

   private var refreshButton: some View {
      Button {
         Task { await controller.refreshAllCharacteristics() }
      } label: {
         Image(systemName: "arrow.clockwise")
      }
      .buttonStyle(.bordered)
      .accessibilityLabel("Refresh mug telemetry")
   }

   private var presetsCard: some View {
      VStack(alignment: .leading, spacing: 10) {
         Text("Drink Presets")
            .font(.headline)
         HStack(spacing: 10) {
            ForEach(controller.settings.presets) { preset in
               Button {
                  Task { await controller.applyPreset(preset) }
               } label: {
                  VStack(spacing: 4) {
                     Image(systemName: preset.symbolName)
                        .font(.title3)
                     Text(preset.name)
                        .font(.caption.weight(.semibold))
                     Text(EmberProtocolCodec.formatTemperature(preset.temperatureCelsius, unit: controller.temperatureUnit, includeDecimal: false))
                        .font(.caption2.monospacedDigit())
                        .foregroundStyle(.secondary)
                  }
                  .frame(maxWidth: .infinity)
                  .padding(.vertical, 10)
               }
               .buttonStyle(.bordered)
            }
         }
      }
      .padding(16)
      .background(.regularMaterial, in: RoundedRectangle(cornerRadius: 16))
   }

   private var statusGrid: some View {
      LazyVGrid(columns: [GridItem(.adaptive(minimum: 180), spacing: 12)], spacing: 12) {
         metricCard(
            title: "Battery",
            value: controller.battery.map { "\($0.percent)%" } ?? "--",
            detail: controller.battery.map { $0.onChargingBase ? "On Coaster" : "On Battery" } ?? "Unavailable",
            systemImage: controller.battery?.onChargingBase == true ? "battery.100percent.bolt" : "battery.75percent"
         )
         metricCard(
            title: "Liquid Level",
            value: controller.liquidLevelPercent.map { "\($0)%" } ?? "--",
            detail: controller.liquidStateDisplay,
            systemImage: "drop.fill"
         )
         metricCard(
            title: "LED Indicator",
            value: controller.ledColor.hex,
            detail: controller.modelInfo.supportsLedColor ? "Confirmed by mug" : "Not supported",
            systemImage: "lightbulb.led.fill",
            tint: PerfectCupTheme.swiftUIColor(from: controller.ledColor)
         )
         metricCard(
            title: "Firmware",
            value: controller.firmware.map { "v\($0.firmwareVersion)" } ?? "--",
            detail: controller.firmwareDisplay,
            systemImage: "cpu"
         )
      }
   }

   private func metricCard(
      title: String,
      value: String,
      detail: String,
      systemImage: String,
      tint: Color = PerfectCupTheme.brandStart
   ) -> some View {
      VStack(alignment: .leading, spacing: 6) {
         HStack {
            Image(systemName: systemImage)
               .foregroundStyle(tint)
            Text(title)
               .font(.caption.weight(.semibold))
               .foregroundStyle(.secondary)
         }
         Text(value)
            .font(.title3.bold().monospacedDigit())
         Text(detail)
            .font(.caption)
            .foregroundStyle(.secondary)
            .lineLimit(1)
      }
      .frame(maxWidth: .infinity, alignment: .leading)
      .padding(14)
      .background(.regularMaterial, in: RoundedRectangle(cornerRadius: 14))
   }

   private var historyChartCard: some View {
      VStack(alignment: .leading, spacing: 10) {
         HStack {
            Text("Session Temperature History")
               .font(.headline)
            Spacer()
            Text("\(controller.telemetryHistory.count) samples")
               .font(.caption)
               .foregroundStyle(.secondary)
         }
         if controller.telemetryHistory.isEmpty {
            Text("Telemetry samples appear here as your mug reports updates.")
               .font(.caption)
               .foregroundStyle(.secondary)
               .padding(.vertical, 12)
         } else {
            Chart(controller.telemetryHistory) { sample in
               if let temp = sample.currentTempCelsius {
                  let display = controller.temperatureUnit == .fahrenheit
                     ? EmberProtocolCodec.celsiusToFahrenheit(temp)
                     : temp
                  LineMark(
                     x: .value("Time", sample.timestampUtc),
                     y: .value("Drink", display)
                  )
                  .foregroundStyle(PerfectCupTheme.brandStart)
               }
               if let target = sample.targetTempCelsius, target > 0 {
                  let display = controller.temperatureUnit == .fahrenheit
                     ? EmberProtocolCodec.celsiusToFahrenheit(target)
                     : target
                  LineMark(
                     x: .value("Time", sample.timestampUtc),
                     y: .value("Target", display)
                  )
                  .foregroundStyle(.secondary)
                  .lineStyle(StrokeStyle(lineWidth: 1, dash: [4, 4]))
               }
            }
            .frame(height: 160)
         }
      }
      .padding(16)
      .background(.regularMaterial, in: RoundedRectangle(cornerRadius: 16))
   }

   private var enduranceCard: some View {
      let summary = controller.batteryEndurance
      return VStack(alignment: .leading, spacing: 10) {
         HStack {
            Text("Battery Health & Endurance")
               .font(.headline)
            Spacer()
            Text(summary.hardwareHealthStatus)
               .font(.caption)
               .foregroundStyle(.secondary)
         }
         Text(summary.headline)
            .font(.subheadline.weight(.semibold))
         Text(summary.detail)
            .font(.caption)
            .foregroundStyle(.secondary)
         Text(controller.guidedCalibrationMessage)
            .font(.caption)
            .foregroundStyle(.secondary)
         HStack(spacing: 10) {
            if controller.guidedCalibrationState == .waitingForPrep || controller.guidedCalibrationState == .running {
               Button("Cancel Guided Test", role: .destructive) {
                  controller.cancelGuidedCalibration()
               }
               .buttonStyle(.bordered)
            } else {
               Button("Start Guided Test") {
                  Task { _ = await controller.startGuidedCalibration() }
               }
               .buttonStyle(.bordered)
            }
            if summary.totalTrials > 0 {
               Button("Reset History", role: .destructive) {
                  controller.resetBatteryEnduranceHistory()
               }
               .buttonStyle(.bordered)
            }
         }
      }
      .padding(16)
      .background(.regularMaterial, in: RoundedRectangle(cornerRadius: 16))
   }

   private func syncDraftFromController() {
      draftTargetDisplay = MugDashboardState.targetToDisplayValue(
         controller.targetTempCelsius,
         unit: controller.temperatureUnit
      )
   }
}

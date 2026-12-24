// Copyright (c) 2026 James Maes (KofTwentyTwo)
// SPDX-License-Identifier: MIT

import AppKit
import PerfectCupCore
import PerfectCupUI
import SwiftUI

public enum MacMenuBarPresentation {
   public static func symbolName(
      isConnected: Bool,
      liquidState: EmberLiquidState
   ) -> String {
      guard isConnected else { return "mug" }
      switch liquidState {
      case .empty: return "mug"
      case .heating: return "flame.fill"
      case .targetTemperature: return "mug.fill"
      default: return "mug.fill"
      }
   }

   public static func menuBarText(
      isConnected: Bool,
      liquidState: EmberLiquidState,
      currentTempCelsius: Double?,
      unit: EmberTemperatureUnit,
      battery: EmberBatteryInfo?,
      showBatteryWhenCharging: Bool
   ) -> String? {
      guard isConnected else { return nil }
      if liquidState != .empty, let temp = currentTempCelsius {
         return EmberProtocolCodec.formatTemperature(temp, unit: unit, includeDecimal: false)
      }
      if liquidState == .empty,
         showBatteryWhenCharging,
         let battery,
         battery.onChargingBase,
         battery.percent < 100
      {
         return "\(battery.percent)%"
      }
      return nil
   }
}

enum MacNavigationTab: String, CaseIterable, Identifiable {
   case home = "Home"
   case devices = "Devices"
   case settings = "Settings"
   case diagnostics = "Diagnostics"
   case about = "About"

   var id: String { rawValue }

   var systemImage: String {
      switch self {
      case .home: return "mug.fill"
      case .devices: return "antenna.radiowaves.left.and.right"
      case .settings: return "slider.horizontal.3"
      case .diagnostics: return "waveform.path.ecg"
      case .about: return "info.circle"
      }
   }
}

@main
struct PerfectCupMacApp: App {
   @State private var controller: EmberMugController
   @State private var selectedTab: MacNavigationTab = .home
   private let notifications = MacNotificationAdapter()

   init() {
      let transport = CoreBluetoothEmberTransport()
      let mugController = EmberMugController(transport: transport)
      let notifier = MacNotificationAdapter()
      mugController.onAlert = { alert in
         notifier.post(alert: alert)
      }
      _controller = State(initialValue: mugController)
   }

   var body: some Scene {
      MenuBarExtra {
         MenuBarPopoverView(controller: controller, makeLiveTransport: { CoreBluetoothEmberTransport() })
      } label: {
         HStack(spacing: 4) {
            Image(systemName: MacMenuBarPresentation.symbolName(
               isConnected: controller.isConnected,
               liquidState: controller.liquidState
            ))
            if let text = MacMenuBarPresentation.menuBarText(
               isConnected: controller.isConnected,
               liquidState: controller.liquidState,
               currentTempCelsius: controller.currentTempCelsius,
               unit: controller.temperatureUnit,
               battery: controller.battery,
               showBatteryWhenCharging: controller.settings.showBatteryInMenuBarWhenCharging
            ) {
               Text(text)
                  .monospacedDigit()
            }
         }
      }
      .menuBarExtraStyle(.window)

      Window("PerfectCup", id: "dashboard") {
         NavigationSplitView {
            List(MacNavigationTab.allCases, selection: $selectedTab) { tab in
               Label(tab.rawValue, systemImage: tab.systemImage)
                  .tag(tab)
            }
            .navigationSplitViewColumnWidth(min: 170, ideal: 190)
         } detail: {
            switch selectedTab {
            case .home:
               MugDashboardView(controller: controller, onOpenDevices: { selectedTab = .devices })
                  .navigationTitle("Home")
            case .devices:
               DevicesView(controller: controller, makeLiveTransport: { CoreBluetoothEmberTransport() })
                  .navigationTitle("Devices")
            case .settings:
               PersonalizationAndSettingsView(controller: controller)
                  .navigationTitle("Personalization & Settings")
            case .diagnostics:
               DiagnosticsView(controller: controller)
                  .navigationTitle("GATT Diagnostics")
            case .about:
               MacAboutView()
                  .navigationTitle("About PerfectCup")
            }
         }
         .frame(minWidth: 740, minHeight: 520)
         .task {
            notifications.requestAuthorizationIfBundled()
            await controller.loadKnownDevices()
         }
      }
      .defaultSize(width: 900, height: 640)

      Settings {
         PersonalizationAndSettingsView(controller: controller)
            .frame(width: 480, height: 520)
      }
   }
}

struct MacAboutView: View {
   var body: some View {
      VStack(spacing: 14) {
         Image(systemName: "mug.fill")
            .font(.system(size: 48))
            .foregroundStyle(PerfectCupTheme.brandGradient)
         Text("PerfectCup")
            .font(.title.bold())
         Text("Monitor and control your Ember Bluetooth LE coffee mug from the macOS menu bar and desktop.")
            .font(.subheadline)
            .foregroundStyle(.secondary)
            .multilineTextAlignment(.center)
            .frame(maxWidth: 420)
         Text("Version \(Bundle.main.infoDictionary?["CFBundleShortVersionString"] as? String ?? "1.0.0-dev")")
            .font(.caption.monospaced())
            .foregroundStyle(.secondary)
         Link("Project Home (git.kof22.com)", destination: URL(string: "https://git.kof22.com/KofTwentyTwo/PerfectCup")!)
         Text("Copyright © 2026 James Maes · MIT License")
            .font(.caption)
            .foregroundStyle(.secondary)
      }
      .padding(32)
      .frame(maxWidth: .infinity, maxHeight: .infinity)
   }
}

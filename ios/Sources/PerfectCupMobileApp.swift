// Copyright (c) 2026 James Maes (KofTwentyTwo)
// SPDX-License-Identifier: MIT

import PerfectCupCore
import PerfectCupUI
import SwiftUI
import UserNotifications

private enum MobileSection: String, CaseIterable, Identifiable {
   case home = "Home"
   case devices = "Devices"
   case settings = "Settings"
   case diagnostics = "Diagnostics"

   var id: String { rawValue }

   var systemImage: String {
      switch self {
      case .home: return "mug.fill"
      case .devices: return "antenna.radiowaves.left.and.right"
      case .settings: return "slider.horizontal.3"
      case .diagnostics: return "waveform.path.ecg"
      }
   }
}

private final class MobileNotificationDelegate: NSObject, UNUserNotificationCenterDelegate, Sendable {
   func userNotificationCenter(
      _ center: UNUserNotificationCenter,
      willPresent notification: UNNotification
   ) async -> UNNotificationPresentationOptions {
      [.banner, .sound]
   }
}

@main
struct PerfectCupMobileApp: App {
   @State private var controller: EmberMugController
   private let notificationDelegate = MobileNotificationDelegate()

   init() {
      let delegate = notificationDelegate
      UNUserNotificationCenter.current().delegate = delegate
      let transport = CoreBluetoothEmberTransport()
      let mugController = EmberMugController(transport: transport)
      mugController.onAlert = { alert in
         let content = UNMutableNotificationContent()
         content.title = alert.title
         content.body = alert.message
         content.sound = .default
         let request = UNNotificationRequest(identifier: alert.id.uuidString, content: content, trigger: nil)
         UNUserNotificationCenter.current().add(request)
      }
      _controller = State(initialValue: mugController)
   }

   var body: some Scene {
      WindowGroup {
         AdaptiveMobileShell(controller: controller)
            .task {
               _ = try? await UNUserNotificationCenter.current().requestAuthorization(options: [.alert, .sound])
               await controller.loadKnownDevices()
            }
      }
   }
}

private struct AdaptiveMobileShell: View {
   @Bindable var controller: EmberMugController
   @Environment(\.horizontalSizeClass) private var horizontalSizeClass
   @State private var selectedSection: MobileSection? = .home

   private var tabSelection: Binding<MobileSection> {
      Binding(
         get: { selectedSection ?? .home },
         set: { selectedSection = $0 }
      )
   }

   var body: some View {
      if horizontalSizeClass == .regular {
         NavigationSplitView {
            List(MobileSection.allCases, selection: $selectedSection) { section in
               Label(section.rawValue, systemImage: section.systemImage)
                  .tag(section)
            }
            .navigationTitle("PerfectCup")
         } detail: {
            detailView(for: selectedSection ?? .home)
         }
         .tint(PerfectCupTheme.brandStart)
      } else {
         TabView(selection: tabSelection) {
            ForEach(MobileSection.allCases) { section in
               NavigationStack {
                  detailView(for: section)
               }
               .tabItem {
                  Label(section.rawValue, systemImage: section.systemImage)
               }
               .tag(section)
            }
         }
         .tint(PerfectCupTheme.brandStart)
      }
   }

   @ViewBuilder
   private func detailView(for section: MobileSection) -> some View {
      switch section {
      case .home:
         MugDashboardView(controller: controller, onOpenDevices: { selectedSection = .devices })
            .navigationTitle("PerfectCup")
      case .devices:
         DevicesView(controller: controller, makeLiveTransport: { CoreBluetoothEmberTransport() })
            .navigationTitle("Devices")
      case .settings:
         PersonalizationAndSettingsView(controller: controller)
            .navigationTitle("Settings")
      case .diagnostics:
         DiagnosticsView(controller: controller)
            .navigationTitle("Diagnostics")
      }
   }
}

// Copyright (c) 2026 James Maes (KofTwentyTwo)
// SPDX-License-Identifier: MIT

import Foundation
import PerfectCupCore
import UserNotifications

@MainActor
final class MacNotificationAdapter {
   private var hasBundleIdentifier: Bool {
      Bundle.main.bundleIdentifier != nil && Bundle.main.bundleURL.pathExtension == "app"
   }

   func requestAuthorizationIfBundled() {
      guard hasBundleIdentifier else { return }
      UNUserNotificationCenter.current().requestAuthorization(options: [.alert, .sound]) { _, _ in }
   }

   func post(alert: MugAlert) {
      guard hasBundleIdentifier else { return }
      let content = UNMutableNotificationContent()
      content.title = alert.title
      content.body = alert.message
      content.sound = .default
      let request = UNNotificationRequest(identifier: alert.id.uuidString, content: content, trigger: nil)
      UNUserNotificationCenter.current().add(request)
   }
}

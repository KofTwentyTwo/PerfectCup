// Copyright (c) 2026 James Maes (KofTwentyTwo)
// SPDX-License-Identifier: MIT

import PerfectCupCore
import SwiftUI

public enum PerfectCupTheme {
   public static let brandStart = Color(red: 0xC2 / 255.0, green: 0x41 / 255.0, blue: 0x0C / 255.0)
   public static let brandEnd = Color(red: 0x7C / 255.0, green: 0x2D / 255.0, blue: 0x12 / 255.0)

   public static let brandGradient = LinearGradient(
      colors: [brandStart, brandEnd],
      startPoint: .topLeading,
      endPoint: .bottomTrailing
   )

   public static func accentColor(for state: EmberLiquidState, isConnected: Bool) -> Color {
      guard isConnected else { return .secondary }
      switch state {
      case .heating: return Color(red: 0xEA / 255.0, green: 0x58 / 255.0, blue: 0x0C / 255.0)
      case .targetTemperature: return Color(red: 0x16 / 255.0, green: 0xA3 / 255.0, blue: 0x4A / 255.0)
      case .cooling: return Color(red: 0x02 / 255.0, green: 0x84 / 255.0, blue: 0xC7 / 255.0)
      default: return brandStart
      }
   }

   public static func swiftUIColor(from led: EmberLedColor) -> Color {
      Color(
         red: Double(led.red) / 255.0,
         green: Double(led.green) / 255.0,
         blue: Double(led.blue) / 255.0,
         opacity: Double(led.alpha) / 255.0
      )
   }

   public static let curatedLedSwatches: [(name: String, color: EmberLedColor)] = [
      ("Ember Copper", EmberLedColor(red: 0xE0, green: 0x5A, blue: 0x1E)),
      ("Warm White", EmberLedColor(red: 0xFF, green: 0xF4, blue: 0xE0)),
      ("Crimson", EmberLedColor(red: 0xDC, green: 0x26, blue: 0x26)),
      ("Emerald", EmberLedColor(red: 0x16, green: 0xA3, blue: 0x4A)),
      ("Ocean", EmberLedColor(red: 0x02, green: 0x84, blue: 0xC7)),
      ("Violet", EmberLedColor(red: 0x7C, green: 0x3A, blue: 0xED)),
      ("Gold", EmberLedColor(red: 0xEA, green: 0xB3, blue: 0x08)),
      ("Pure White", EmberLedColor.white)
   ]
}

// Copyright (c) 2026 James Maes (KofTwentyTwo)
// SPDX-License-Identifier: MIT

import PerfectCupCore
import Testing
@testable import PerfectCupMac

@Suite("macOS Menu Bar Presentation")
struct MacMenuBarLogicTests {
   @Test("Menu bar text displays rounded temperature when mug has liquid")
   func showsTemperatureWithLiquid() {
      let text = MacMenuBarPresentation.menuBarText(
         isConnected: true,
         liquidState: .heating,
         currentTempCelsius: 56.5,
         unit: .fahrenheit,
         battery: EmberBatteryInfo(percent: 80, onChargingBase: false, temperatureCelsius: 36.0),
         showBatteryWhenCharging: true
      )
      #expect(text == "134°F")
      #expect(MacMenuBarPresentation.symbolName(isConnected: true, liquidState: .heating) == "flame.fill")
   }

   @Test("Menu bar text displays battery percent when empty and charging")
   func showsBatteryWhenEmptyCharging() {
      let text = MacMenuBarPresentation.menuBarText(
         isConnected: true,
         liquidState: .empty,
         currentTempCelsius: nil,
         unit: .celsius,
         battery: EmberBatteryInfo(percent: 72, onChargingBase: true, temperatureCelsius: nil),
         showBatteryWhenCharging: true
      )
      #expect(text == "72%")
      #expect(MacMenuBarPresentation.symbolName(isConnected: true, liquidState: .empty) == "mug")
   }

   @Test("Menu bar hides text when disconnected")
   func hidesWhenDisconnected() {
      let text = MacMenuBarPresentation.menuBarText(
         isConnected: false,
         liquidState: .unknown,
         currentTempCelsius: 55.0,
         unit: .celsius,
         battery: nil,
         showBatteryWhenCharging: true
      )
      #expect(text == nil)
      #expect(MacMenuBarPresentation.symbolName(isConnected: false, liquidState: .heating) == "mug")
   }
}

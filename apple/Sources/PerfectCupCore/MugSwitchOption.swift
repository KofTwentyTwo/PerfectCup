// Copyright (c) 2026 James Maes (KofTwentyTwo)
// SPDX-License-Identifier: MIT

import Foundation

/// A mug entry available for quick selection from the menu bar or device switcher.
public struct MugSwitchOption: Identifiable, Sendable, Equatable {
   public let id: String
   public let name: String
   public let detail: String
   public let isActive: Bool
   public let isConnected: Bool
   public let isSimulated: Bool

   public init(
      id: String,
      name: String,
      detail: String,
      isActive: Bool,
      isConnected: Bool,
      isSimulated: Bool
   ) {
      self.id = id
      self.name = name
      self.detail = detail
      self.isActive = isActive
      self.isConnected = isConnected
      self.isSimulated = isSimulated
   }
}

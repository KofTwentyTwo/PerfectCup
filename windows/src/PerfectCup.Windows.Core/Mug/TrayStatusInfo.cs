/*
 * Copyright (c) 2026 James Maes
 * SPDX-License-Identifier: MIT
 */

namespace PerfectCup.Windows.Core.Mug;

/// <summary>Computed display values driving the Windows system tray icon badge and tooltip.</summary>
public sealed record TrayStatusInfo(
   bool IsConnected,
   string BadgeText,
   string TooltipText,
   string AccentHex,
   bool IsHeating,
   bool IsAtTarget,
   bool IsEmpty);

/*
 * Copyright (c) 2026 James Maes
 * SPDX-License-Identifier: MIT
 */

namespace PerfectCup.Windows.Core.Mug;

/// <summary>Event arguments carrying an updated <see cref="TrayStatusInfo"/>.</summary>
public sealed class TrayStatusChangedEventArgs(TrayStatusInfo status) : EventArgs
{
   /// <summary>The latest system tray status descriptor.</summary>
   public TrayStatusInfo Status { get; } = status;
}

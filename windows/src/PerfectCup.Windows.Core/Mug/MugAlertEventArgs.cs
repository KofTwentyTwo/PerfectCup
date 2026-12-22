/*
 * Copyright (c) 2026 James Maes
 * SPDX-License-Identifier: MIT
 */

namespace PerfectCup.Windows.Core.Mug;

/// <summary>Event arguments carrying a <see cref="MugAlert"/> to present as a Windows toast notification.</summary>
public sealed class MugAlertEventArgs(MugAlert alert) : EventArgs
{
   /// <summary>The alert to display.</summary>
   public MugAlert Alert { get; } = alert;
}

/*
 * Copyright (c) 2026 James Maes
 * SPDX-License-Identifier: MIT
 */

namespace PerfectCup.Windows.Core.Mug;

/// <summary>A user-facing desktop notification triggered by live mug telemetry.</summary>
public sealed record MugAlert(MugAlertKind Kind, string Title, string Message);

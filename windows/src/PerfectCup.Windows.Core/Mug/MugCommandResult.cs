/*
 * Copyright (c) 2026 James Maes
 * SPDX-License-Identifier: MIT
 */


namespace PerfectCup.Windows.Core.Mug;

/// <summary>Outcome of a single mug command so overlapping operations never share mutable success flags.</summary>
public readonly record struct MugCommandResult(bool Succeeded, string? ErrorMessage = null, double? ConfirmedTargetCelsius = null)
{
   /// <summary>Creates a successful command result.</summary>
   public static MugCommandResult Success(double? confirmedTargetCelsius = null)
      => new(Succeeded: true, ErrorMessage: null, ConfirmedTargetCelsius: confirmedTargetCelsius);



   /// <summary>Creates a failed command result with a user-facing error message.</summary>
   public static MugCommandResult Failure(string errorMessage)
      => new(Succeeded: false, ErrorMessage: errorMessage, ConfirmedTargetCelsius: null);
}

/*
 * Copyright (c) 2026 James Maes
 * SPDX-License-Identifier: MIT
 */

namespace PerfectCup.Windows.Cli;

/// <summary>Entry point: delegates command-line execution to <see cref="CliApp"/>.</summary>
internal static class Program
{
   /// <summary>Runs one CLI command and returns its process exit code.</summary>
   internal static Task<int> Main(string[] args) => CliApp.RunAsync(args, Console.Out, Console.Error);
}

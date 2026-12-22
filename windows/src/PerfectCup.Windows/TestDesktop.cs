/*
 * Copyright (c) 2026 James Maes
 * SPDX-License-Identifier: MIT
 */

using System.Runtime.InteropServices;


namespace PerfectCup.Windows;

/// <summary>Checks the test desktop independently in the UI automation host and WinUI app.</summary>
internal static class TestDesktop
{
   internal static string? Requested => Environment.GetEnvironmentVariable("PERFECTCUP_TEST_DESKTOP");



   /// <summary>Match the current thread's native desktop to the private one allocated by the runner.</summary>
   internal static bool IsIsolated()
   {
      const string Prefix = "PerfectCupTests-";
      if(Requested is not { } name || !name.StartsWith(Prefix, StringComparison.Ordinal)
         || !Guid.TryParseExact(name.AsSpan(Prefix.Length), "N", out _))
      {
         return false;
      }

      char[] buffer = new char[128];
      return GetUserObjectInformationW(GetThreadDesktop(GetCurrentThreadId()), 2, buffer, buffer.Length * sizeof(char), out int bytes)
         && name.AsSpan().SequenceEqual(buffer.AsSpan(0, bytes / sizeof(char) - 1));
   }



   [DllImport("kernel32.dll")]
   private static extern uint GetCurrentThreadId();



   [DllImport("user32.dll")]
   private static extern nint GetThreadDesktop(uint id);



   [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
   [return: MarshalAs(UnmanagedType.Bool)]
   private static extern bool GetUserObjectInformationW(nint handle, int index, [Out] char[] data, int size, out int needed);
}

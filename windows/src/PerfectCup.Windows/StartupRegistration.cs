/*
 * Copyright (c) 2026 James Maes
 * SPDX-License-Identifier: MIT
 */

using Microsoft.Win32;


namespace PerfectCup.Windows;

/// <summary>
/// Manages the per-user Windows sign-in startup entry under <c>HKCU\...\Run</c>, launching
/// PerfectCup with <c>--minimized</c> so it starts quietly in the system tray.
/// </summary>
internal static class StartupRegistration
{
   private const string RunKeyPath = @"Software\Microsoft\Windows\CurrentVersion\Run";
   private const string ValueName = "PerfectCup";



   /// <summary>Enables or removes the per-user Windows startup registry entry.</summary>
   internal static bool Apply(bool enabled)
   {
      try
      {
         using RegistryKey? key = Registry.CurrentUser.OpenSubKey(RunKeyPath, writable: true);
         if(key is null)
         {
            return false;
         }

         if(!enabled)
         {
            key.DeleteValue(ValueName, throwOnMissingValue: false);
            return true;
         }

         string? processPath = Environment.ProcessPath;
         if(string.IsNullOrWhiteSpace(processPath))
         {
            return false;
         }

         key.SetValue(ValueName, $"\"{processPath}\" --minimized", RegistryValueKind.String);
         return true;
      }
      catch(Exception ex) when(ex is UnauthorizedAccessException or System.Security.SecurityException or IOException)
      {
         App.Log.Warning($"Could not update Start with Windows setting: {ex.Message}");
         return false;
      }
   }
}

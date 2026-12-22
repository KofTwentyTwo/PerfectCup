/*
 * Copyright (c) 2026 James Maes
 * SPDX-License-Identifier: MIT
 */

using KofTwentyTwo.AppKit.Logging;
using KofTwentyTwo.AppKit.WinUI;
using Microsoft.UI.Xaml;


namespace PerfectCup.Windows;

/// <summary>The application: installs AppKit's crash net and saved theme, then creates the main window.</summary>
public partial class App : Application
{
   private static MainWindow? s_mainWindow;



   /// <summary>Installs the crash net and applies the saved theme before any window exists.</summary>
   public App()
   {
      InitializeComponent();
      WinUIShell.InstallCrashNet(this, () => Log);
      WinUIShell.ApplyTheme(this, AppIdentity.SettingsStore.Load().ThemeKind);
   }



   /// <summary>The app-wide activity log.</summary>
   internal static IActivityLog Log { get; } = AppIdentity.CreateLog();



   /// <summary>Brings the running main window forward when a second instance redirects activation here.</summary>
   internal static void ActivateExistingMainWindow()
   {
      MainWindow? window = s_mainWindow;
      window?.DispatcherQueue.TryEnqueue(window.BringToForeground);
   }



   /// <summary>Logs startup, creates the main window, and activates it unless launched with <c>--minimized</c>.</summary>
   protected override void OnLaunched(LaunchActivatedEventArgs args)
   {
      Log.Info($"{AppIdentity.Info.DisplayName} started.");
      var window = new MainWindow();
      s_mainWindow = window;
      if(!Program.StartMinimized)
      {
         window.Activate();
      }
   }
}

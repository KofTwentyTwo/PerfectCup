/*
 * Copyright (c) 2026 James Maes
 * SPDX-License-Identifier: MIT
 */

using KofTwentyTwo.AppKit;
using KofTwentyTwo.AppKit.Logging;
using KofTwentyTwo.AppKit.Settings;
using PerfectCup.Windows.Core.Mug;


namespace PerfectCup.Windows.Core;

/// <summary>
/// The application's identity, declared once and shared by the windows, the tray shell,
/// and the tests. AppKit derives the data folder (%LOCALAPPDATA%\perfectcup-windows), the
/// data-folder override variable, the log file names, and the credential prefix from <see cref="Info"/>.
/// </summary>
public static class AppIdentity
{
   /// <summary>Who the app is: id, names, links, credits, and brand.</summary>
   public static AppInfo Info { get; } = new()
   {
      Id = "perfectcup-windows",
      DisplayName = "PerfectCup",
      Tagline = "Ember Bluetooth mug monitor and controls for Windows",
      Description = "Monitor and control your Ember Bluetooth coffee mug from the Windows desktop.",
      RepositoryUrl = new Uri("https://git.kof22.com/KofTwentyTwo/PerfectCup.Windows"),
      Author = "James Maes",
      Copyright = "Copyright (c) 2026 James Maes",
      // Keep the gradient in step with the mark (regenerate both with AppKit's BrandTool).
      Brand = new AppBrand
      {
         GradientStart = "#C2410C",
         GradientEnd = "#7C2D12",
         IconSvgPath = "Assets/Brand/app-icon.svg",
         IconIcoPath = "Assets/Brand/app.ico",
      },
      Attributions =
      [
         new("KofTwentyTwo.AppKit", "MIT License"),
         new("CommunityToolkit.Mvvm", "MIT License"),
         new("Velopack", "MIT License"),
         new("Windows App SDK / WinUI 3", "MIT License, with Microsoft binary components"),
         new(".NET Runtime", "MIT License"),
         new("Ember BLE protocol documentation (orlopau/ember-mug, sopelj/python-ember-mug)", "MIT License"),
      ],
   };



   /// <summary>Where the app keeps its per-user data; honors the data-folder override variable.</summary>
   public static AppPaths Paths { get; } = new(Info);



   /// <summary>Loads and saves <see cref="AppSettings"/> at <see cref="AppPaths.SettingsFile"/>.</summary>
   public static SettingsStore<AppSettings> SettingsStore { get; } = new(Paths.SettingsFile, AppSettingsContext.Default.AppSettings);



   /// <summary>Loads and saves per-mug battery endurance trials under <see cref="AppPaths.DataRoot"/>.</summary>
   public static BatteryEnduranceStore BatteryEnduranceStore { get; } = new(Paths.GetFile("battery-endurance.json"));



   /// <summary>Creates the app's daily activity log under <see cref="AppPaths.LogsDirectory"/>.</summary>
   public static IActivityLog CreateLog() => FileActivityLog.ForApp(Info, Paths);
}

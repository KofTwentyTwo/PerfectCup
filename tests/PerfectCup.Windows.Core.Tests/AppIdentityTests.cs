/*
 * Copyright (c) 2026 James Maes
 * SPDX-License-Identifier: MIT
 */

using KofTwentyTwo.AppKit.Logging;
using KofTwentyTwo.AppKit.Settings;


namespace PerfectCup.Windows.Core.Tests;

/// <summary>Tests of the app's identity and the services derived from it.</summary>
public class AppIdentityTests
{
   /// <summary>Info: the id and display name are the app's.</summary>
   [Fact]
   public void Info_IdentifiesTheApp()
   {
      Assert.Equal("perfectcup-windows", AppIdentity.Info.Id);
      Assert.Equal("PerfectCup", AppIdentity.Info.DisplayName);
      Assert.EndsWith("_DATA_DIR", AppIdentity.Info.DataDirectoryVariable, StringComparison.Ordinal);
      Assert.Equal("https://git.kof22.com/KofTwentyTwo/PerfectCup.Windows", AppIdentity.Info.RepositoryUrl?.ToString());
      Assert.NotEmpty(AppIdentity.Info.Attributions);
   }



   /// <summary>Paths and SettingsStore: settings live in the app's data folder.</summary>
   [Fact]
   public void SettingsStore_UsesTheAppsSettingsFile()
   {
      Assert.Equal(AppIdentity.Paths.SettingsFile, AppIdentity.SettingsStore.Path);
      Assert.EndsWith("settings.json", AppIdentity.SettingsStore.Path, StringComparison.Ordinal);
   }



   /// <summary>CreateLog: writes daily files in the app's logs folder, named after the id.</summary>
   [Fact]
   public void CreateLog_WritesToTheAppsLogsFolder()
   {
      IActivityLog log = AppIdentity.CreateLog();
      Assert.Equal(AppIdentity.Paths.LogsDirectory, log.LogDirectory);
      Assert.StartsWith("perfectcup-windows-", Path.GetFileName(log.CurrentLogFilePath), StringComparison.Ordinal);
   }
}



/// <summary>Tests of <see cref="AppSettings"/> and <see cref="TemperaturePreset"/> sanitization and persistence.</summary>
public class AppSettingsTests
{
   /// <summary>Sanitize: repairs nulls, out-of-range poll intervals, empty presets, and shell settings.</summary>
   [Fact]
   public void Sanitize_RepairsInvalidValues()
   {
      var settings = new AppSettings
      {
         LastDeviceName = null!,
         PollIntervalSeconds = 1,
         LowBatteryAlertThreshold = 42,
         Presets = null!,
         Theme = "Purple",
      };

      settings.Sanitize();

      Assert.Equal("", settings.LastDeviceName);
      Assert.Equal(AppSettings.MinPollIntervalSeconds, settings.PollIntervalSeconds);
      Assert.Equal(15, settings.LowBatteryAlertThreshold);
      Assert.Equal(3, settings.Presets.Count);
      Assert.Equal("System", settings.Theme);
   }



   /// <summary>Sanitize: repairs individual presets and clamps poll interval upper bound.</summary>
   [Fact]
   public void Sanitize_ClampsPresetsAndUpperPollBound()
   {
      var settings = new AppSettings
      {
         PollIntervalSeconds = 999,
         Presets =
         [
            new TemperaturePreset { Name = "   ", TemperatureCelsius = 10.0 },
            new TemperaturePreset { Name = "  Hot Tea  ", TemperatureCelsius = 99.0 },
         ],
      };

      settings.Sanitize();

      Assert.Equal(AppSettings.MaxPollIntervalSeconds, settings.PollIntervalSeconds);
      Assert.Equal("Preset", settings.Presets[0].Name);
      Assert.Equal(TemperaturePreset.MinCelsius, settings.Presets[0].TemperatureCelsius);
      Assert.Equal("Hot Tea", settings.Presets[1].Name);
      Assert.Equal(TemperaturePreset.MaxCelsius, settings.Presets[1].TemperatureCelsius);
   }



   /// <summary>Sanitize: empty preset list restores default presets.</summary>
   [Fact]
   public void Sanitize_EmptyPresetsRestoresDefaults()
   {
      var settings = new AppSettings { Presets = [] };
      settings.Sanitize();
      Assert.Equal(3, settings.Presets.Count);
   }



   /// <summary>Round trip: settings survive save and load through the source-generated JSON context.</summary>
   [Fact]
   public void SaveAndLoad_PreservesDeviceAndPreferences()
   {
      using var temp = new TempDirectory();
      var store = new SettingsStore<AppSettings>(temp.File("settings.json"), AppSettingsContext.Default.AppSettings);
      var original = new AppSettings
      {
         LastDeviceAddress = 0x112233445566UL,
         LastDeviceName = "Desk Mug",
         AutoReconnect = false,
         CloseToTray = false,
         PollIntervalSeconds = 30,
      };

      Assert.True(store.Save(original));
      AppSettings loaded = store.Load();
      Assert.Equal(0x112233445566UL, loaded.LastDeviceAddress);
      Assert.Equal("Desk Mug", loaded.LastDeviceName);
      Assert.False(loaded.AutoReconnect);
      Assert.False(loaded.CloseToTray);
      Assert.Equal(30, loaded.PollIntervalSeconds);
   }
}

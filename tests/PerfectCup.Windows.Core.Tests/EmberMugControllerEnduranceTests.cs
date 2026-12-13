/*
 * Copyright (c) 2026 James Maes
 * SPDX-License-Identifier: MIT
 */

using KofTwentyTwo.AppKit.Settings;
using PerfectCup.Windows.Core.Bluetooth;
using PerfectCup.Windows.Core.Ember;
using PerfectCup.Windows.Core.Mug;


namespace PerfectCup.Windows.Core.Tests;

/// <summary>Controller integration tests for shared dashboard properties, heater toggle, and hybrid battery endurance.</summary>
public sealed class EmberMugControllerEnduranceTests : IDisposable
{
   private readonly string _tempDir = Path.Combine(Path.GetTempPath(), "pcw-ctrl-endurance-" + Guid.NewGuid().ToString("N"));



   /// <inheritdoc/>
   public void Dispose()
   {
      if(Directory.Exists(_tempDir))
      {
         Directory.Delete(_tempDir, recursive: true);
      }
   }



   /// <summary>Controller exposes shared dashboard display properties and toggles heater cleanly.</summary>
   [Fact]
   public async Task Controller_DashboardPropertiesAndHeaterToggle()
   {
      (EmberMugController controller, SimulatedEmberTransport _, MutableClock _) = CreateHarness();
      await using EmberMugController disposed = controller;

      Assert.False(await controller.StartGuidedCalibrationAsync());
      Assert.False(controller.ResetBatteryEnduranceHistory());
      Assert.Equal(BatteryEnduranceTracker.HardwareHealthNotReported, controller.BatteryHealthStatus);

      await controller.LoadPairedDevicesAsync();
      await controller.ConnectAsync(SimulatedEmberTransport.DefaultAddress);

      Assert.Equal("Desk Mug", controller.ConsistentMugName);
      Assert.True(controller.IsHeaterOn);
      Assert.Equal("Turn Heater Off", controller.HeaterActionLabel);
      Assert.Contains("Battery temperature:", controller.BatteryTemperatureDisplay, StringComparison.Ordinal);
      Assert.Contains("%", controller.BatteryChargeDisplay, StringComparison.Ordinal);
      Assert.NotEqual("--", controller.BatteryCoasterDisplay, StringComparer.Ordinal);
      Assert.NotEqual("--", controller.LiquidSummaryDisplay, StringComparer.Ordinal);
      Assert.Equal("Updated just now", controller.LastUpdatedDisplay);
      Assert.Contains("sample(s)", controller.ChartAccessibleSummary, StringComparison.Ordinal);
      Assert.Empty(controller.BatteryEnduranceTrials);

      await controller.ToggleHeaterAsync();
      Assert.False(controller.IsHeaterOn);
      Assert.Equal("Heater Off", controller.HeaterStatusDisplay);
      Assert.Equal("Resume Heating", controller.HeaterActionLabel);

      await controller.ToggleHeaterAsync();
      Assert.True(controller.IsHeaterOn);

      // Connecting & renaming updates the Devices list entry and preserves custom name across generic advertisements.
      await controller.SetMugNameAsync("White");
      Assert.Equal("White", controller.ConsistentMugName);
      Assert.Contains(controller.DiscoveredMugs, m => m.BluetoothAddress == SimulatedEmberTransport.DefaultAddress && string.Equals(m.LocalName, "White", StringComparison.Ordinal));
      Assert.Equal("White", controller.SelectedMug?.LocalName);
   }



   /// <summary>Controller drives guided calibration through completion, JSON export, and reset.</summary>
   [Fact]
   public async Task Controller_GuidedCalibrationCompletionExportAndReset()
   {
      (EmberMugController controller, SimulatedEmberTransport transport, MutableClock clock) = CreateHarness();
      await using EmberMugController disposed = controller;

      await controller.LoadPairedDevicesAsync();
      await controller.ConnectAsync(SimulatedEmberTransport.DefaultAddress);

      Assert.True(await controller.StartGuidedCalibrationAsync());
      Assert.NotEqual(GuidedCalibrationState.Idle, controller.GuidedCalibrationState);
      Assert.NotEmpty(controller.GuidedCalibrationMessage);
      controller.CancelGuidedCalibration();
      Assert.Equal(GuidedCalibrationState.Cancelled, controller.GuidedCalibrationState);

      await transport.WriteCharacteristicAsync(EmberUuids.Battery, [95, 0, 0x0E, 0x0F]);
      await controller.RefreshAllCharacteristicsAsync();
      Assert.True(await controller.StartGuidedCalibrationAsync());
      Assert.Equal(GuidedCalibrationState.Running, controller.GuidedCalibrationState);

      clock.Advance(TimeSpan.FromMinutes(4));
      await transport.WriteCharacteristicAsync(EmberUuids.Battery, [50, 0, 0x72, 0x0F]);
      await controller.RefreshAllCharacteristicsAsync();

      clock.Advance(TimeSpan.FromMinutes(4));
      await transport.WriteCharacteristicAsync(EmberUuids.Battery, [5, 0, 0x72, 0x0F]);
      await controller.RefreshAllCharacteristicsAsync();

      Assert.Equal(GuidedCalibrationState.Completed, controller.GuidedCalibrationState);
      Assert.Single(controller.BatteryEnduranceTrials);
      Assert.Equal(1, controller.BatteryEndurance.TotalTrials);

      string json = controller.BuildDebugJson();
      Assert.Contains("BatteryHealthStatus", json, StringComparison.Ordinal);
      Assert.Contains("BatteryEndurance", json, StringComparison.Ordinal);

      Assert.True(controller.ResetBatteryEnduranceHistory());
      Assert.Empty(controller.BatteryEnduranceTrials);
   }



   /// <summary>Remembered mug name is restored in the Devices list when Windows reports generic "Ember Ceramic Mug".</summary>
   [Fact]
   public async Task Controller_PreservesRememberedMugNameOverGenericBleAdvertisement()
   {
      string runDir = Path.Combine(_tempDir, Guid.NewGuid().ToString("N"));
      Directory.CreateDirectory(runDir);
      var settingsStore = new SettingsStore<AppSettings>(Path.Combine(runDir, "settings.json"), AppSettingsContext.Default.AppSettings);
      var enduranceStore = new BatteryEnduranceStore(Path.Combine(runDir, "battery-endurance.json"));
      var settings = new AppSettings
      {
         LastDeviceAddress = SimulatedEmberTransport.DefaultAddress,
         LastDeviceName = "White",
         AutoReconnect = false,
      };
      var transport = new SimulatedEmberTransport();

      await using var controller = new EmberMugController(transport, settings, settingsStore, new RecordingLog(), new MutableClock(DateTimeOffset.UtcNow), enduranceStore);
      await controller.LoadPairedDevicesAsync();
      Assert.Equal("White", controller.DiscoveredMugs[0].LocalName);

      // Subsequent generic BLE scan advertisement does not clobber the custom name; empty mug-name notification is ignored safely.
      await controller.StartScanAsync();
      await controller.StopScanAsync();
      Assert.Equal("White", controller.DiscoveredMugs[0].LocalName);

      await controller.ConnectAsync(SimulatedEmberTransport.DefaultAddress);
      Assert.Equal("Desk Mug", controller.DiscoveredMugs[0].LocalName);
      await transport.WriteCharacteristicAsync(EmberUuids.MugName, [0x20]);
      await controller.RefreshAllCharacteristicsAsync();
      Assert.Equal("Desk Mug", controller.DiscoveredMugs[0].LocalName);
   }



   /// <summary>Creates an isolated controller, simulated transport, and mutable clock.</summary>
   private (EmberMugController Controller, SimulatedEmberTransport Transport, MutableClock Clock) CreateHarness()
   {
      string runDir = Path.Combine(_tempDir, Guid.NewGuid().ToString("N"));
      Directory.CreateDirectory(runDir);
      var settingsStore = new SettingsStore<AppSettings>(Path.Combine(runDir, "settings.json"), AppSettingsContext.Default.AppSettings);
      var enduranceStore = new BatteryEnduranceStore(Path.Combine(runDir, "battery-endurance.json"));
      var clock = new MutableClock(new DateTimeOffset(2026, 12, 13, 16, 0, 0, TimeSpan.Zero));
      var transport = new SimulatedEmberTransport();
      var controller = new EmberMugController(transport, new AppSettings(), settingsStore, new RecordingLog(), clock, enduranceStore);
      return (controller, transport, clock);
   }



   /// <summary>Controllable clock for deterministic endurance duration tests.</summary>
   private sealed class MutableClock(DateTimeOffset initialUtc) : TimeProvider
   {
      private DateTimeOffset _now = initialUtc;

      public void Advance(TimeSpan delta) => _now += delta;

      public override DateTimeOffset GetUtcNow() => _now;

      public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
   }
}

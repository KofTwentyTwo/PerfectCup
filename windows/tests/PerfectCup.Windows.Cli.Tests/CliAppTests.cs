/*
 * Copyright (c) 2026 James Maes
 * SPDX-License-Identifier: MIT
 */

using PerfectCup.Windows.Core.Bluetooth;
using PerfectCup.Windows.Core.Ember;


namespace PerfectCup.Windows.Cli.Tests;

/// <summary>In-process tests driving every command and error branch of <see cref="CliApp"/>.</summary>
public class CliAppTests
{
   /// <summary>Keep every command in this test process away from the user's settings and history.</summary>
   static CliAppTests()
   {
      Environment.SetEnvironmentVariable("PERFECTCUP_WINDOWS_DATA_DIR", Directory.CreateTempSubdirectory("pc-cli-").FullName);
   }



   private sealed class FixedClock : TimeProvider
   {
      public override DateTimeOffset GetUtcNow() => new(2026, 12, 12, 14, 0, 0, TimeSpan.Zero);

      public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
   }



   /// <summary>Runs the CLI against an optional custom transport factory and captures stdout/stderr.</summary>
   private static async Task<(int Code, string Output, string Error)> RunAsync(
      Func<bool, IEmberBluetoothTransport>? factory,
      params string[] args)
   {
      using var output = new StringWriter();
      using var error = new StringWriter();
      int code = await CliApp.RunAsync(args, output, error, factory, new FixedClock());
      return (code, output.ToString(), error.ToString());
   }



   /// <summary>Help, version, no-args, unknown command, and null-argument checks behave as documented.</summary>
   [Fact]
   public async Task Basics_HelpVersionUnknownAndValidation()
   {
      (int noArgsCode, string noArgsOut, _) = await RunAsync(null);
      Assert.Equal(CliApp.UsageError, noArgsCode);
      Assert.Contains("Usage:", noArgsOut, StringComparison.Ordinal);

      foreach(string flag in new[] { "--help", "-h", "help" })
      {
         (int helpCode, string helpOut, _) = await RunAsync(null, flag);
         Assert.Equal(CliApp.Success, helpCode);
         Assert.Equal(CliApp.Usage() + Environment.NewLine, helpOut);
      }

      foreach(string flag in new[] { "--version", "version" })
      {
         (int verCode, string verOut, _) = await RunAsync(null, flag);
         Assert.Equal(CliApp.Success, verCode);
         Assert.StartsWith("PerfectCup ", verOut, StringComparison.Ordinal);
      }

      (int unknownCode, _, string unknownErr) = await RunAsync(null, "unknown-cmd");
      Assert.Equal(CliApp.UsageError, unknownCode);
      Assert.Contains("Unknown command 'unknown-cmd'", unknownErr, StringComparison.Ordinal);

      await Assert.ThrowsAsync<ArgumentNullException>(() => CliApp.RunAsync(null!, TextWriter.Null, TextWriter.Null));
      await Assert.ThrowsAsync<ArgumentNullException>(() => CliApp.RunAsync([], null!, TextWriter.Null));
      await Assert.ThrowsAsync<ArgumentNullException>(() => CliApp.RunAsync([], TextWriter.Null, null!));
      Assert.Equal(CliApp.Success, await Program.Main(["--version"]));

      var nullLog = new CliApp.NullActivityLog();
      Assert.Equal("", nullLog.LogDirectory);
      Assert.Equal("", nullLog.CurrentLogFilePath);
      nullLog.Error("ignored");
   }



   /// <summary>Core telemetry, temperature, unit, LED, rename, clock, and endurance commands succeed in --simulated mode.</summary>
   [Fact]
   public async Task SimulatedCommands_SucceedEndToEnd()
   {
      (int scanCode, string scanOut, _) = await RunAsync(null, "scan", "--simulated");
      Assert.Equal(CliApp.Success, scanCode);
      Assert.Contains("Ember Mug 2", scanOut, StringComparison.Ordinal);

      (int statusCode, string statusOut, _) = await RunAsync(null, "status", "--simulated");
      Assert.Equal(CliApp.Success, statusCode);
      Assert.Contains("Desk Mug", statusOut, StringComparison.Ordinal);

      (int jsonCode, string jsonOut, _) = await RunAsync(null, "status", "--json", "--simulated");
      Assert.Equal(CliApp.Success, jsonCode);
      Assert.Contains("[REDACTED]", jsonOut, StringComparison.Ordinal);
      Assert.DoesNotContain("Desk Mug", jsonOut, StringComparison.Ordinal);

      (int detailedJsonCode, string detailedJsonOut, _) = await RunAsync(null, "status", "--json", "--include-identifiers", "--simulated");
      Assert.Equal(CliApp.Success, detailedJsonCode);
      Assert.Contains("Desk Mug", detailedJsonOut, StringComparison.Ordinal);

      Assert.Equal(CliApp.Success, (await RunAsync(null, "set-temp", "57.5", "--unit", "c", "--simulated")).Code);
      Assert.Equal(CliApp.Success, (await RunAsync(null, "set-temp", "120", "--unit", "f", "--simulated")).Code);
      Assert.Equal(CliApp.UsageError, (await RunAsync(null, "set-temp", "NaN", "--simulated")).Code);
      Assert.Equal(CliApp.Success, (await RunAsync(null, "set-temp", "135", "--unit", "f", "--simulated")).Code);
      Assert.Equal(CliApp.Success, (await RunAsync(null, "step-temp", "2", "--simulated")).Code);
      Assert.Equal(CliApp.Success, (await RunAsync(null, "heater-off", "--simulated")).Code);
      Assert.Equal(CliApp.Success, (await RunAsync(null, "heater-on", "--simulated")).Code);
      Assert.Equal(CliApp.Success, (await RunAsync(null, "set-unit", "c", "--simulated")).Code);
      Assert.Equal(CliApp.Success, (await RunAsync(null, "set-unit", "f", "--simulated")).Code);
      Assert.Equal(CliApp.Success, (await RunAsync(null, "set-led", "#C2410C", "--simulated")).Code);
      Assert.Equal(CliApp.Success, (await RunAsync(null, "rename", "Lab Mug", "--simulated")).Code);
      Assert.Equal(CliApp.Success, (await RunAsync(null, "sync-clock", "--simulated")).Code);

      (int histCode, string histOut, _) = await RunAsync(null, "battery-history", "--simulated");
      Assert.Equal(CliApp.Success, histCode);
      Assert.Contains("Not reported by mug", histOut, StringComparison.Ordinal);

      (int histJsonCode, string histJsonOut, _) = await RunAsync(null, "battery-history", "--json", "--simulated");
      Assert.Equal(CliApp.Success, histJsonCode);
      Assert.Contains("BatteryEndurance", histJsonOut, StringComparison.Ordinal);

      (int testCode, string testOut, _) = await RunAsync(null, "battery-test", "--simulated");
      Assert.Equal(CliApp.Success, testCode);
      Assert.Contains("Waiting for prep", testOut, StringComparison.Ordinal);

      (int resetCode, string resetOut, _) = await RunAsync(null, "battery-test", "--reset", "--simulated");
      Assert.Equal(CliApp.Success, resetCode);
      Assert.Contains("Cleared saved battery endurance history", resetOut, StringComparison.Ordinal);
   }



   /// <summary>Extended UI-parity commands (pair, presets, claim-udsk, raw GATT, settings, --device) succeed cleanly.</summary>
   [Fact]
   public async Task ExtendedUiParityCommands_SucceedAndEnforceDeviceSelection()
   {
      (int pairCode, string pairOut, _) = await RunAsync(null, "pair", "--simulated");
      Assert.Equal(CliApp.Success, pairCode);
      Assert.Contains("Paired with", pairOut, StringComparison.Ordinal);

      (int presetsCode, string presetsOut, _) = await RunAsync(null, "presets");
      Assert.Equal(CliApp.Success, presetsCode);
      Assert.Contains("Coffee", presetsOut, StringComparison.Ordinal);

      Assert.Equal(CliApp.Success, (await RunAsync(null, "apply-preset", "Tea", "--simulated")).Code);
      Assert.Equal(CliApp.Failure, (await RunAsync(null, "apply-preset", "NoSuchPreset", "--simulated")).Code);

      Assert.Equal(CliApp.Success, (await RunAsync(null, "claim-udsk", "--simulated")).Code);

      (int rawReadCode, string rawReadOut, _) = await RunAsync(null, "read-raw", "TargetTemperature", "--simulated");
      Assert.Equal(CliApp.Success, rawReadCode);
      Assert.Contains("Target Temperature:", rawReadOut, StringComparison.Ordinal);

      (int rawReadShortCode, _, _) = await RunAsync(null, "read-raw", "0x0003", "--simulated");
      Assert.Equal(CliApp.Success, rawReadShortCode);

      (int rawReadGuidCode, string rawReadDskOut, _) = await RunAsync(null, "read-raw", EmberUuids.Dsk.ToString("D"), "--simulated");
      Assert.Equal(CliApp.Success, rawReadGuidCode);
      Assert.Contains("[REDACTED]", rawReadDskOut, StringComparison.Ordinal);

      Assert.Equal(CliApp.Success, (await RunAsync(null, "write-raw", "TargetTemperature", "7C 15", "--simulated")).Code);

      (int settingsCode, string settingsOut, _) = await RunAsync(null, "settings", "--auto-reconnect", "false", "--notifications", "true", "--low-battery", "10");
      Assert.Equal(CliApp.Success, settingsCode);
      Assert.Contains("AutoReconnect: False", settingsOut, StringComparison.Ordinal);
      Assert.Contains("LowBatteryAlertThreshold: 10%", settingsOut, StringComparison.Ordinal);

      // Device selection by name and address works; unknown filter fails; ambiguous multi-mug mutating call fails.
      Assert.Equal(CliApp.Success, (await RunAsync(null, "status", "--device", "Ceramic", "--simulated")).Code);
      Assert.Equal(CliApp.Failure, (await RunAsync(null, "status", "--device", "Nonexistent", "--simulated")).Code);
      (int ambigCode, _, string ambigErr) = await RunAsync(_ => new MultiMugTransport(), "heater-off");
      Assert.Equal(CliApp.Failure, ambigCode);
      Assert.Contains("--device", ambigErr, StringComparison.Ordinal);
      Assert.Equal(CliApp.Success, (await RunAsync(_ => new MultiMugTransport(), "status", "--device", "11:22:33:44:55:66")).Code);
   }



   /// <summary>Settings command fails cleanly when the settings file cannot be written.</summary>
   [Fact]
   public async Task SettingsCommand_ReturnsFailureWhenSaveFails()
   {
      string settingsPath = PerfectCup.Windows.Core.AppIdentity.SettingsStore.Path;
      string? backup = File.Exists(settingsPath) ? File.ReadAllText(settingsPath) : null;
      if(backup is not null)
      {
         File.Delete(settingsPath);
      }

      Directory.CreateDirectory(settingsPath);
      try
      {
         (int failSaveCode, _, string failSaveErr) = await RunAsync(null, "settings", "--auto-reconnect", "true");
         Assert.Equal(CliApp.Failure, failSaveCode);
         Assert.Contains("Could not save settings", failSaveErr, StringComparison.Ordinal);
      }
      finally
      {
         Directory.Delete(settingsPath, recursive: true);
         if(backup is not null)
         {
            File.WriteAllText(settingsPath, backup);
         }
      }
   }



   /// <summary>Invalid flags, missing values, and out-of-range inputs return UsageError or Failure.</summary>
   [Fact]
   public async Task InvalidArguments_ReturnUsageOrFailureCodes()
   {
      Assert.Equal(CliApp.UsageError, (await RunAsync(null, "scan", "--bad")).Code);
      Assert.Equal(CliApp.UsageError, (await RunAsync(null, "pair", "--bad")).Code);
      Assert.Equal(CliApp.UsageError, (await RunAsync(null, "status", "--bad")).Code);
      Assert.Equal(CliApp.UsageError, (await RunAsync(null, "set-temp")).Code);
      Assert.Equal(CliApp.UsageError, (await RunAsync(null, "set-temp", "55", "--unit", "k")).Code);
      Assert.Equal(CliApp.UsageError, (await RunAsync(null, "set-temp", "55", "--bogus")).Code);
      Assert.Equal(CliApp.Failure, (await RunAsync(null, "set-temp", "99", "--simulated")).Code);
      Assert.Equal(CliApp.UsageError, (await RunAsync(null, "step-temp", "0")).Code);
      Assert.Equal(CliApp.UsageError, (await RunAsync(null, "heater-off", "extra")).Code);
      Assert.Equal(CliApp.UsageError, (await RunAsync(null, "heater-on", "extra")).Code);
      Assert.Equal(CliApp.UsageError, (await RunAsync(null, "presets", "extra")).Code);
      Assert.Equal(CliApp.UsageError, (await RunAsync(null, "apply-preset")).Code);
      Assert.Equal(CliApp.UsageError, (await RunAsync(null, "set-unit")).Code);
      Assert.Equal(CliApp.UsageError, (await RunAsync(null, "set-unit", "k")).Code);
      Assert.Equal(CliApp.UsageError, (await RunAsync(null, "set-led")).Code);
      Assert.Equal(CliApp.UsageError, (await RunAsync(null, "set-led", "not-a-color")).Code);
      Assert.Equal(CliApp.UsageError, (await RunAsync(null, "rename")).Code);
      Assert.Equal(CliApp.Failure, (await RunAsync(null, "rename", "WayTooLongForAnEmberMug")).Code);
      Assert.Equal(CliApp.UsageError, (await RunAsync(null, "sync-clock", "--bad")).Code);
      Assert.Equal(CliApp.UsageError, (await RunAsync(null, "claim-udsk", "--bad")).Code);
      Assert.Equal(CliApp.UsageError, (await RunAsync(null, "read-raw", "not-a-char")).Code);
      Assert.Equal(CliApp.UsageError, (await RunAsync(null, "write-raw", "TargetTemperature")).Code);
      Assert.Equal(CliApp.UsageError, (await RunAsync(null, "battery-history", "--bad")).Code);
      Assert.Equal(CliApp.UsageError, (await RunAsync(null, "battery-test", "--bad")).Code);
      Assert.Equal(CliApp.UsageError, (await RunAsync(null, "settings", "--bad")).Code);
   }



   /// <summary>Commands handle empty discovery, failed refreshes, and connection errors gracefully.</summary>
   [Fact]
   public async Task NoDevicesAndFailedConnections_ReportCleanFailures()
   {
      Func<bool, IEmberBluetoothTransport> emptyFactory = _ => new EmptyTransport(failConnect: false);

      (int scanCode, string scanOut, _) = await RunAsync(emptyFactory, "scan");
      Assert.Equal(CliApp.Success, scanCode);
      Assert.Contains("No Ember mugs found.", scanOut, StringComparison.Ordinal);

      Assert.Equal(CliApp.Failure, (await RunAsync(emptyFactory, "pair")).Code);
      Assert.Equal(CliApp.Failure, (await RunAsync(emptyFactory, "status")).Code);
      Assert.Equal(CliApp.Failure, (await RunAsync(emptyFactory, "set-temp", "55")).Code);
      Assert.Equal(CliApp.Failure, (await RunAsync(emptyFactory, "step-temp", "1")).Code);
      Assert.Equal(CliApp.Failure, (await RunAsync(emptyFactory, "heater-off")).Code);
      Assert.Equal(CliApp.Failure, (await RunAsync(emptyFactory, "heater-on")).Code);
      Assert.Equal(CliApp.Failure, (await RunAsync(emptyFactory, "apply-preset", "Coffee")).Code);
      Assert.Equal(CliApp.Failure, (await RunAsync(emptyFactory, "set-unit", "c")).Code);
      Assert.Equal(CliApp.Failure, (await RunAsync(emptyFactory, "set-led", "#FFFFFF")).Code);
      Assert.Equal(CliApp.Failure, (await RunAsync(emptyFactory, "rename", "Desk")).Code);
      Assert.Equal(CliApp.Failure, (await RunAsync(emptyFactory, "sync-clock")).Code);
      Assert.Equal(CliApp.Failure, (await RunAsync(emptyFactory, "claim-udsk")).Code);
      Assert.Equal(CliApp.Failure, (await RunAsync(emptyFactory, "read-raw", "TargetTemperature")).Code);
      Assert.Equal(CliApp.Failure, (await RunAsync(emptyFactory, "write-raw", "TargetTemperature", "7C 15")).Code);
      Assert.Equal(CliApp.Failure, (await RunAsync(emptyFactory, "battery-history")).Code);
      Assert.Equal(CliApp.Failure, (await RunAsync(emptyFactory, "battery-test")).Code);

      (int writeCode, _, string writeErr) = await RunAsync(_ => new EmptyTransport(true, rejectWrites: true), "heater-off");
      Assert.Equal(CliApp.Failure, writeCode);
      Assert.Contains("Write refused", writeErr, StringComparison.Ordinal);

      (int readFailCode, _, _) = await RunAsync(_ => new EmptyTransport(true, rejectWrites: true), "read-raw", "TargetTemperature");
      Assert.Equal(CliApp.Failure, readFailCode);

      (int refreshFailCode, _, _) = await RunAsync(_ => new EmptyTransport(true, rejectWrites: true, failRefresh: true), "status");
      Assert.Equal(CliApp.Failure, refreshFailCode);

      Func<bool, IEmberBluetoothTransport> failingConnectFactory = _ => new EmptyTransport(failConnect: true);
      (int failCode, _, string failErr) = await RunAsync(failingConnectFactory, "status");
      Assert.Equal(CliApp.Failure, failCode);
      Assert.Contains("Connect refused", failErr, StringComparison.Ordinal);
   }



   /// <summary>Headless calibration polls until cutoff or a lost connection, and reports adapter and write failures.</summary>
   [Fact]
   public async Task GuidedTest_MonitorsUntilCutoffOrFailure()
   {
      var mug = new SimulatedEmberTransport();
      using var output = new StringWriter();
      int samples = 0;
      int result = await CliApp.RunAsync(["battery-test"], output, TextWriter.Null, _ => mug, new FixedClock(), async _ =>
      {
         Assert.True(++samples <= 2);
         await mug.WriteCharacteristicAsync(EmberUuids.Battery, [(byte)(samples == 1 ? 95 : 5), 0]);
      });
      Assert.Equal(CliApp.Success, result);
      Assert.Contains("calibration complete", output.ToString(), StringComparison.Ordinal);
      var lost = new SimulatedEmberTransport();
      Assert.Equal(CliApp.Failure, await CliApp.RunAsync(["battery-test"], TextWriter.Null, TextWriter.Null, _ => lost, new FixedClock(), _ =>
      {
         lost.SimulateConnectionDrop();
         return Task.CompletedTask;
      }));
      Assert.Equal(CliApp.Failure, (await RunAsync(_ => new EmptyTransport(true, rejectWrites: true), "battery-test")).Code);
      Assert.Equal(CliApp.Failure, (await RunAsync(_ => new EmptyTransport(false, failScan: true), "scan")).Code);
      Assert.Equal(CliApp.Failure, (await RunAsync(_ => new EmptyTransport(false, failScan: true), "status")).Code);
   }



   /// <summary>Minimal test transport exposing two paired mugs to verify unambiguous --device selection.</summary>
   private sealed class MultiMugTransport : IEmberBluetoothTransport
   {
      public event EventHandler<DiscoveredMugEventArgs>? DeviceDiscovered
      {
         add { }
         remove { }
      }

      public event EventHandler<CharacteristicNotificationEventArgs>? CharacteristicNotified
      {
         add { }
         remove { }
      }

      public event EventHandler<ConnectionLostEventArgs>? ConnectionLost
      {
         add { }
         remove { }
      }

      public event EventHandler<ScanStoppedEventArgs>? ScanStopped
      {
         add { }
         remove { }
      }

      public bool IsScanning => false;

      public bool IsConnected { get; private set; }

      public Task<IReadOnlyList<DiscoveredMug>> GetPairedDevicesAsync(CancellationToken cancellationToken = default)
         => Task.FromResult<IReadOnlyList<DiscoveredMug>>(
         [
            new DiscoveredMug(0x112233445566UL, "Mug A", -55, true, EmberModelInfo.Unknown, [], null, "", DateTimeOffset.UtcNow),
            new DiscoveredMug(0x665544332211UL, "Mug B", -60, true, EmberModelInfo.Unknown, [], null, "", DateTimeOffset.UtcNow),
         ]);

      public Task StartScanningAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

      public Task StopScanningAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

      public Task<bool> PairAsync(ulong bluetoothAddress, CancellationToken cancellationToken = default) => Task.FromResult(true);

      public Task ConnectAsync(ulong bluetoothAddress, CancellationToken cancellationToken = default)
      {
         IsConnected = true;
         return Task.CompletedTask;
      }

      public Task DisconnectAsync(CancellationToken cancellationToken = default)
      {
         IsConnected = false;
         return Task.CompletedTask;
      }

      public Task<IReadOnlyList<GattCharacteristicSnapshot>> ReadAllCharacteristicsAsync(CancellationToken cancellationToken = default)
         => Task.FromResult<IReadOnlyList<GattCharacteristicSnapshot>>([]);

      public Task<byte[]?> ReadCharacteristicAsync(Guid characteristicUuid, CancellationToken cancellationToken = default)
         => Task.FromResult<byte[]?>(null);

      public Task WriteCharacteristicAsync(Guid characteristicUuid, byte[] payload, CancellationToken cancellationToken = default)
         => Task.CompletedTask;

      public ValueTask DisposeAsync() => ValueTask.CompletedTask;
   }



   /// <summary>Minimal test transport covering zero-device scans and connection/refresh errors.</summary>
   private sealed class EmptyTransport(bool failConnect, bool rejectWrites = false, bool failScan = false, bool failRefresh = false) : IEmberBluetoothTransport
   {
      public event EventHandler<DiscoveredMugEventArgs>? DeviceDiscovered;

      public event EventHandler<CharacteristicNotificationEventArgs>? CharacteristicNotified
      {
         add { }
         remove { }
      }

      public event EventHandler<ConnectionLostEventArgs>? ConnectionLost
      {
         add { }
         remove { }
      }

      public event EventHandler<ScanStoppedEventArgs>? ScanStopped
      {
         add { }
         remove { }
      }

      public bool IsScanning { get; private set; }

      public bool IsConnected => false;

      public Task<IReadOnlyList<DiscoveredMug>> GetPairedDevicesAsync(CancellationToken cancellationToken = default)
         => Task.FromResult<IReadOnlyList<DiscoveredMug>>([]);

      public Task StartScanningAsync(CancellationToken cancellationToken = default)
      {
         if(failScan)
         {
            throw new InvalidOperationException("No adapter");
         }

         IsScanning = true;
         if(failConnect)
         {
            DeviceDiscovered?.Invoke(this, new DiscoveredMugEventArgs(new DiscoveredMug(
               0x112233445566UL,
               "Unreachable Mug",
               -80,
               false,
               Core.Ember.EmberModelInfo.Unknown,
               [],
               null,
               "",
               DateTimeOffset.UtcNow)));
         }

         return Task.CompletedTask;
      }

      public Task StopScanningAsync(CancellationToken cancellationToken = default)
      {
         IsScanning = false;
         return Task.CompletedTask;
      }

      public Task<bool> PairAsync(ulong bluetoothAddress, CancellationToken cancellationToken = default)
         => Task.FromResult(false);

      public Task ConnectAsync(ulong bluetoothAddress, CancellationToken cancellationToken = default)
         => rejectWrites ? Task.CompletedTask : throw new InvalidOperationException("Connect refused");

      public Task DisconnectAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

      public Task<IReadOnlyList<GattCharacteristicSnapshot>> ReadAllCharacteristicsAsync(CancellationToken cancellationToken = default)
         => failRefresh ? throw new InvalidOperationException("Refresh failed") : Task.FromResult<IReadOnlyList<GattCharacteristicSnapshot>>([]);

      public Task<byte[]?> ReadCharacteristicAsync(Guid characteristicUuid, CancellationToken cancellationToken = default)
         => Task.FromResult<byte[]?>(null);

      public Task WriteCharacteristicAsync(Guid characteristicUuid, byte[] payload, CancellationToken cancellationToken = default)
         => rejectWrites ? throw new InvalidOperationException("Write refused") : Task.CompletedTask;

      public ValueTask DisposeAsync() => ValueTask.CompletedTask;
   }
}

/*
 * Copyright (c) 2026 James Maes
 * SPDX-License-Identifier: MIT
 */

using PerfectCup.Windows.Core.Bluetooth;
using PerfectCup.Windows.Core.Ember;
using PerfectCup.Windows.Core.Mug;


namespace PerfectCup.Windows.Core.Tests;

/// <summary>Deterministic tests for <see cref="TargetAdjustmentCoordinator"/>, command isolation, and stale-poll protection.</summary>
public sealed class TargetAdjustmentCoordinatorTests
{
   /// <summary>Fake clock with controllable timer firing for deterministic debounce testing.</summary>
   private sealed class ManualTimeProvider : TimeProvider
   {
      private readonly List<ManualTimer> _timers = [];
      private DateTimeOffset _now = new(2026, 12, 23, 12, 0, 0, TimeSpan.Zero);

      public override DateTimeOffset GetUtcNow() => _now;

      public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
      {
         var timer = new ManualTimer(callback, state, _now + dueTime);
         _timers.Add(timer);
         return timer;
      }

      public void Advance(TimeSpan delta)
      {
         _now += delta;
         foreach(ManualTimer timer in _timers.ToArray())
         {
            if(!timer.Disposed && timer.FireAt <= _now)
            {
               timer.Fire();
            }
         }
      }

      private sealed class ManualTimer(TimerCallback callback, object? state, DateTimeOffset fireAt) : ITimer
      {
         private bool _fired;

         public DateTimeOffset FireAt { get; private set; } = fireAt;

         public bool Disposed { get; private set; }

         public bool Change(TimeSpan dueTime, TimeSpan period)
         {
            if(Disposed)
            {
               return false;
            }

            FireAt = dueTime == Timeout.InfiniteTimeSpan ? DateTimeOffset.MaxValue : FireAt + dueTime;
            return true;
         }

         public void Fire()
         {
            if(!_fired && !Disposed)
            {
               _fired = true;
               callback(state);
            }
         }

         public void Dispose() => Disposed = true;

         public ValueTask DisposeAsync()
         {
            Disposed = true;
            return ValueTask.CompletedTask;
         }
      }
   }



   /// <summary>Ten rapid taps coalesce into one final write after the debounce interval.</summary>
   [Fact]
   public void RapidSteps_CoalesceIntoSingleWrite()
   {
      var clock = new ManualTimeProvider();
      var writes = new List<double>();
      using var coordinator = new TargetAdjustmentCoordinator(
         (celsius, _) =>
         {
            writes.Add(celsius);
            return Task.FromResult(MugCommandResult.Success(celsius));
         },
         clock,
         TimeSpan.FromMilliseconds(350));

      coordinator.ResetForSession(0x112233445566UL, 1, 55.0);
      Assert.Equal(0x112233445566UL, coordinator.SessionAddress);
      Assert.Equal(1, coordinator.SessionGeneration);
      Assert.Equal(55.0, coordinator.ConfirmedTargetCelsius);
      Assert.False(coordinator.HasPendingChange);
      Assert.False(coordinator.IsCommitting);
      Assert.False(coordinator.Step(0, EmberTemperatureUnit.Fahrenheit));

      for(int i = 0; i < 10; i++)
      {
         Assert.True(coordinator.Step(1, EmberTemperatureUnit.Fahrenheit));
      }

      Assert.Empty(writes);
      Assert.True(coordinator.HasPendingChange);
      Assert.Equal(60.56, coordinator.RequestedTargetCelsius);
      Assert.Equal(60.56, coordinator.EffectiveTargetCelsius);

      clock.Advance(TimeSpan.FromMilliseconds(350));

      Assert.Single(writes);
      Assert.Equal(60.56, writes[0]);
      Assert.False(coordinator.HasPendingChange);
      Assert.Equal(60.56, coordinator.ConfirmedTargetCelsius);
   }



   /// <summary>A tap during a delayed write is preserved, and Heater Off preempts pending heating without dropping.</summary>
   [Fact]
   public async Task DelayedWrite_PreservesNewerStepAndHeaterOffPreempts()
   {
      var clock = new ManualTimeProvider();
      var writes = new List<double>();
      var gate = new TaskCompletionSource<MugCommandResult>(TaskCreationOptions.RunContinuationsAsynchronously);

      using var coordinator = new TargetAdjustmentCoordinator(
         (celsius, _) =>
         {
            writes.Add(celsius);
            if(writes.Count == 1)
            {
               return gate.Task;
            }

            return Task.FromResult(MugCommandResult.Success(celsius));
         },
         clock,
         TimeSpan.FromMilliseconds(350));

      coordinator.ResetForSession(0xAAUL, 1, 55.0);
      Task<MugCommandResult> presetTask = coordinator.RequestTargetAsync(60.0);
      Assert.True(coordinator.IsCommitting);
      Assert.Single(writes);
      Assert.Equal(60.0, writes[0]);

      // Clicking Heater Off while preset write is in flight must not be discarded.
      Task<MugCommandResult> offTask = coordinator.RequestTargetAsync(0);
      Assert.Equal(0.0, coordinator.EffectiveTargetCelsius);

      // Flush while already committing must not duplicate the in-flight write.
      _ = coordinator.FlushAsync();

      gate.SetResult(MugCommandResult.Success(60.0));
      await Task.WhenAll(presetTask, offTask);

      Assert.Equal([60.0, 0.0], writes);
      Assert.Equal(0.0, coordinator.ConfirmedTargetCelsius);
      Assert.False(coordinator.HasPendingChange);
      Assert.False(coordinator.Step(1, EmberTemperatureUnit.Celsius));
   }



   /// <summary>Debounced steps during an in-flight write defer cleanly, and session resets drop stale completions.</summary>
   [Fact]
   public async Task InFlightWrite_DefersDebouncedStepAndDropsStaleSessionCompletion()
   {
      var clock = new ManualTimeProvider();
      var gate2 = new TaskCompletionSource<MugCommandResult>(TaskCreationOptions.RunContinuationsAsynchronously);
      var secondWriteDone = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
      var writes2 = new List<double>();
      using var coordinator2 = new TargetAdjustmentCoordinator(
         (celsius, _) =>
         {
            writes2.Add(celsius);
            if(writes2.Count == 1)
            {
               return gate2.Task;
            }

            secondWriteDone.TrySetResult();
            return Task.FromResult(MugCommandResult.Success(celsius));
         },
         clock,
         TimeSpan.FromMilliseconds(350));
      int changeCount = 0;
      coordinator2.StateChanged += (_, _) => changeCount++;
      coordinator2.ResetForSession(0xBBUL, 1, 55.0);
      coordinator2.SyncConfirmedTarget(0xBBUL, 1, 55.0);
      coordinator2.SyncConfirmedTarget(0xBBUL, 1, 56.0);
      coordinator2.SyncConfirmedTarget(0xBBUL, 1, 55.0);
      Task<MugCommandResult> inFlight = coordinator2.RequestTargetAsync(58.0);
      Assert.True(coordinator2.Step(1, EmberTemperatureUnit.Celsius));
      gate2.SetResult(MugCommandResult.Success(58.0));
      await inFlight;
      Assert.Equal([58.0], writes2.ToArray());
      clock.Advance(TimeSpan.FromMilliseconds(350));
      await secondWriteDone.Task;
      Assert.Equal([58.0, 58.5], writes2.ToArray());
      Assert.True(changeCount > 0);

      var gate3 = new TaskCompletionSource<MugCommandResult>(TaskCreationOptions.RunContinuationsAsynchronously);
      using var coordinator3 = new TargetAdjustmentCoordinator(
         (_, _) => gate3.Task,
         clock,
         TimeSpan.FromMilliseconds(350));
      coordinator3.ResetForSession(0xCCUL, 1, 55.0);
      Task<MugCommandResult> staleWrite = coordinator3.RequestTargetAsync(59.0);
      coordinator3.ResetForSession(0xDDUL, 2, 52.0);
      gate3.SetResult(MugCommandResult.Success(59.0));
      await staleWrite;
      Assert.Equal(52.0, coordinator3.ConfirmedTargetCelsius);
   }



   /// <summary>Flush commits once, disconnect/mug-switch cancels stale pending targets, and failed writes restore confirmed state.</summary>
   [Fact]
   public async Task FlushDisconnectSwitchAndFailure_BehaveDeterministically()
   {
      var clock = new ManualTimeProvider();
      var writes = new List<double>();
      bool failNext = false;

      using var coordinator = new TargetAdjustmentCoordinator(
         (celsius, _) =>
         {
            writes.Add(celsius);
            return Task.FromResult(failNext
               ? MugCommandResult.Failure("Rejected")
               : MugCommandResult.Success(celsius));
         },
         clock,
         TimeSpan.FromMilliseconds(350));

      // Disconnected requests fail cleanly.
      Assert.False(coordinator.Step(1, EmberTemperatureUnit.Celsius));
      MugCommandResult disconnectedResult = await coordinator.RequestTargetAsync(58.0);
      Assert.False(disconnectedResult.Succeeded);

      // Flush commits an unsent debounce exactly once.
      coordinator.ResetForSession(0x01UL, 1, 55.0);
      Assert.True(coordinator.Step(1, EmberTemperatureUnit.Celsius));
      MugCommandResult flushed = await coordinator.FlushAsync();
      Assert.True(flushed.Succeeded);
      Assert.Equal([55.5], writes);

      // Disconnect cancels pending timer so it never writes later.
      Assert.True(coordinator.Step(1, EmberTemperatureUnit.Celsius));
      coordinator.SyncConfirmedTarget(0, 2, null);
      clock.Advance(TimeSpan.FromSeconds(1));
      Assert.Single(writes);
      Assert.False(coordinator.HasPendingChange);

      // Switching mugs resets pending target; boundary clamps return false when already at max.
      coordinator.SyncConfirmedTarget(0x02UL, 3, TemperaturePreset.MaxCelsius);
      Assert.False(coordinator.Step(1, EmberTemperatureUnit.Celsius));

      // Failed write restores confirmed value and records LastError.
      coordinator.SyncConfirmedTarget(0x02UL, 3, 56.0);
      failNext = true;
      Assert.True(coordinator.Step(1, EmberTemperatureUnit.Celsius));
      MugCommandResult failed = await coordinator.FlushAsync();
      Assert.False(failed.Succeeded);
      Assert.Equal("Rejected", coordinator.LastError);
      Assert.Equal(56.0, coordinator.EffectiveTargetCelsius);
      Assert.False(coordinator.HasPendingChange);

      // Disposing twice is safe and blocks future steps.
      coordinator.Dispose();
      coordinator.Dispose();
      Assert.False(coordinator.Step(1, EmberTemperatureUnit.Celsius));
   }



   /// <summary>Stale full refresh cannot overwrite a newer target write, and BuildDebugJson redacts identifiers by default.</summary>
   [Fact]
   public async Task StalePollDoesNotOverwriteNewerWrite_AndDebugJsonIsShareSafeByDefault()
   {
      var transport = new DelayedRefreshTransport();
      using var settingsDir = new TempSettingsDir();
      var settings = new AppSettings();
      await using var controller = new EmberMugController(
         transport,
         settings,
         settingsDir.Store,
         new RecordingLog());

      await controller.ConnectAsync(0x112233445566UL);
      Assert.True(controller.LastRefreshSucceeded);
      Assert.Equal(55.0, controller.TargetTempCelsius);

      // Start a slow refresh that will return stale 55.0°C, then write 60.0°C while it's in flight.
      transport.HoldNextRefresh();
      Task stalePoll = controller.RefreshAllCharacteristicsAsync();
      MugCommandResult writeResult = await controller.SetTargetTemperatureWithResultAsync(60.0);
      Assert.True(writeResult.Succeeded);
      Assert.Equal(60.0, controller.TargetTempCelsius);

      transport.ReleaseHeldRefresh();
      await stalePoll;
      Assert.Equal(60.0, controller.TargetTempCelsius);

      // Share-safe default debug JSON redacts personal identifiers and DSK/UDSK.
      string shareSafe = controller.BuildDebugJson();
      Assert.DoesNotContain("11:22:33:44:55:66", shareSafe, StringComparison.Ordinal);
      Assert.DoesNotContain("Lab Mug", shareSafe, StringComparison.Ordinal);
      Assert.DoesNotContain("SN-PRIVATE", shareSafe, StringComparison.Ordinal);

      string detailed = controller.BuildDebugJson(includeIdentifiers: true);
      Assert.Contains("11:22:33:44:55:66", detailed, StringComparison.Ordinal);
      Assert.Contains("Lab Mug", detailed, StringComparison.Ordinal);

      using TargetAdjustmentCoordinator coordinator = controller.CreateTargetCoordinator();
      Assert.Equal(controller.ConnectedAddress, coordinator.SessionAddress);
      Assert.Equal(controller.ConnectionGeneration, coordinator.SessionGeneration);
      Assert.Equal(60.0, controller.LastActiveTargetCelsius);
      MugCommandResult viaCoordinator = await coordinator.RequestTargetAsync(59.0);
      Assert.True(viaCoordinator.Succeeded);
      Assert.Equal(59.0, controller.TargetTempCelsius);

      MugCommandResult toggleResult = await controller.ToggleHeaterWithResultAsync();
      Assert.True(toggleResult.Succeeded);
      Assert.Equal(0.0, controller.TargetTempCelsius);
   }



   /// <summary>Stale single reads, refreshes across disconnect, queued writes on disconnect, and non-persisting alerts behave safely.</summary>
   [Fact]
   public async Task ControllerEdgeRaces_HandleStaleReadsAndDisconnectSafely()
   {
      var transport = new DelayedRefreshTransport();
      using var settingsDir = new TempSettingsDir();
      await using var controller = new EmberMugController(
         transport,
         new AppSettings(),
         settingsDir.Store,
         new RecordingLog());

      await controller.ConnectAsync(0x112233445566UL);
      _ = await controller.SetTargetTemperatureWithResultAsync(60.0);

      transport.HoldNextSingleRead();
      Task stalePush = controller.HandleNotificationAsync(new EmberCharacteristicNotification(
         EmberUuids.PushEvent,
         [(byte)EmberPushEventKind.TargetTemperatureChanged],
         DateTimeOffset.UtcNow));
      MugCommandResult resumeResult = await controller.SetTargetTemperatureWithResultAsync(61.0);
      Assert.True(resumeResult.Succeeded);
      transport.ReleaseHeldSingleRead();
      await stalePush;
      Assert.Equal(61.0, controller.TargetTempCelsius);

      transport.HoldNextRefresh();
      Task refreshAcrossDisconnect = controller.RefreshAllCharacteristicsAsync();
      await controller.DisconnectAsync();
      transport.ReleaseHeldRefresh();
      await refreshAcrossDisconnect;
      Assert.False(controller.IsConnected);

      await controller.ConnectAsync(0x112233445566UL);
      transport.HoldNextWrite();
      Task<MugCommandResult> firstWrite = controller.SetTargetTemperatureWithResultAsync(58.0);
      Task<MugCommandResult> secondWrite = controller.SetTargetTemperatureWithResultAsync(59.0);
      await controller.DisconnectAsync();
      transport.ReleaseHeldWrite();
      _ = await firstWrite;
      MugCommandResult afterDisconnect = await secondWrite;
      Assert.False(afterDisconnect.Succeeded);

      await using var quietController = new EmberMugController(
         new DelayedRefreshTransport(),
         new AppSettings(),
         settingsDir.Store,
         new RecordingLog(),
         persistAlertState: false);
      await quietController.ConnectAsync(0x112233445566UL);
      Assert.True(quietController.IsConnected);

      // Manual disconnect preempts an in-flight background poll cleanly.
      var pollTransport = new DelayedRefreshTransport();
      await using var pollController = new EmberMugController(pollTransport, new AppSettings(), settingsDir.Store, new RecordingLog());
      await pollController.ConnectAsync(0x112233445566UL);
      await using var connections = new MugConnections(pollController, new AppSettings(), () => pollController);
      pollTransport.HoldNextRefresh();
      Task inFlightPoll = connections.PollAsync();
      Task disconnectTask = connections.DisconnectAsync();
      pollTransport.ReleaseHeldRefresh();
      await Task.WhenAll(inFlightPoll, disconnectTask);
      Assert.False(pollController.IsConnected);
   }



   private sealed class TempSettingsDir : IDisposable
   {
      private readonly string _path = Path.Combine(Path.GetTempPath(), "pc-coord-" + Guid.NewGuid().ToString("N"));

      public TempSettingsDir()
      {
         Directory.CreateDirectory(_path);
         Store = new KofTwentyTwo.AppKit.Settings.SettingsStore<AppSettings>(
            Path.Combine(_path, "settings.json"),
            AppSettingsContext.Default.AppSettings);
      }

      public KofTwentyTwo.AppKit.Settings.SettingsStore<AppSettings> Store { get; }

      public void Dispose()
      {
         try
         {
            Directory.Delete(_path, recursive: true);
         }
         catch(IOException)
         {
         }
      }
   }



   private sealed class DelayedRefreshTransport : IEmberBluetoothTransport
   {
      private TaskCompletionSource? _holdRefresh;
      private TaskCompletionSource? _activeHold;
      private TaskCompletionSource? _holdSingleRead;
      private TaskCompletionSource? _activeSingleReadHold;
      private TaskCompletionSource? _holdWrite;
      private TaskCompletionSource? _activeWriteHold;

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

      public void HoldNextRefresh() => _holdRefresh = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

      public void ReleaseHeldRefresh()
      {
         _activeHold?.TrySetResult();
         _holdRefresh?.TrySetResult();
      }

      public void HoldNextSingleRead() => _holdSingleRead = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

      public void ReleaseHeldSingleRead()
      {
         _activeSingleReadHold?.TrySetResult();
         _holdSingleRead?.TrySetResult();
      }

      public void HoldNextWrite() => _holdWrite = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

      public void ReleaseHeldWrite()
      {
         _activeWriteHold?.TrySetResult();
         _holdWrite?.TrySetResult();
      }

      public Task<IReadOnlyList<DiscoveredMug>> GetPairedDevicesAsync(CancellationToken cancellationToken = default)
         => Task.FromResult<IReadOnlyList<DiscoveredMug>>([]);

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

      public async Task<IReadOnlyList<GattCharacteristicSnapshot>> ReadAllCharacteristicsAsync(CancellationToken cancellationToken = default)
      {
         if(_holdRefresh is { } hold)
         {
            _holdRefresh = null;
            _activeHold = hold;
            await hold.Task;
         }

         DateTimeOffset now = DateTimeOffset.UtcNow;
         byte[] target = EmberProtocolCodec.EncodeTargetTemperatureCelsius(55.0);
         byte[] name = EmberProtocolCodec.EncodeMugName("Lab Mug");
         byte[] meta = [1, 2, 3, 4, 5, 6, (byte)'-', .. "SN-PRIVATE"u8];
         return
         [
            new GattCharacteristicSnapshot(EmberUuids.StandardService, EmberUuids.TargetTemperature, "Target Temperature", "Read, Write", target, EmberProtocolCodec.FormatHex(target), "55.0°C", null, now),
            new GattCharacteristicSnapshot(EmberUuids.StandardService, EmberUuids.MugName, "Mug Name", "Read, Write", name, EmberProtocolCodec.FormatHex(name), "Lab Mug", null, now),
            new GattCharacteristicSnapshot(EmberUuids.StandardService, EmberUuids.MugId, "Mug ID", "Read", meta, EmberProtocolCodec.FormatHex(meta), "SN-PRIVATE", null, now),
            new GattCharacteristicSnapshot(EmberUuids.StandardService, EmberUuids.LastLocation, "Last Location", "Read", [1, 2, 3], "01 02 03", "01 02 03", null, now),
         ];
      }

      public async Task<byte[]?> ReadCharacteristicAsync(Guid characteristicUuid, CancellationToken cancellationToken = default)
      {
         if(_holdSingleRead is { } hold)
         {
            _holdSingleRead = null;
            _activeSingleReadHold = hold;
            await hold.Task;
         }

         return characteristicUuid == EmberUuids.TargetTemperature
            ? EmberProtocolCodec.EncodeTargetTemperatureCelsius(55.0)
            : null;
      }

      public async Task WriteCharacteristicAsync(Guid characteristicUuid, byte[] payload, CancellationToken cancellationToken = default)
      {
         if(_holdWrite is { } hold)
         {
            _holdWrite = null;
            _activeWriteHold = hold;
            await hold.Task;
         }
      }

      public ValueTask DisposeAsync() => ValueTask.CompletedTask;
   }
}

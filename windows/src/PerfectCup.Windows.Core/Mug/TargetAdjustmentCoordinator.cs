/*
 * Copyright (c) 2026 James Maes
 * SPDX-License-Identifier: MIT
 */

using PerfectCup.Windows.Core.Ember;


namespace PerfectCup.Windows.Core.Mug;

/// <summary>
/// Session-bound target temperature coordinator that provides immediate optimistic stepping,
/// coalesces rapid adjustments into one BLE write, prioritizes Heater Off and presets over
/// scheduled steps, and prevents pending edits from leaking across disconnects or mug switches.
/// </summary>
public sealed class TargetAdjustmentCoordinator : IDisposable
{
   /// <summary>Default debounce delay coalescing rapid +/- taps before committing to the mug.</summary>
   public static readonly TimeSpan DefaultDebounceDelay = TimeSpan.FromMilliseconds(350);

   private readonly Func<double, CancellationToken, Task<MugCommandResult>> _commitTarget;
   private readonly TimeProvider _timeProvider;
   private readonly TimeSpan _debounceDelay;
   private ulong _sessionAddress;
   private long _sessionGeneration;
   private double? _confirmedTargetCelsius;
   private double? _requestedTargetCelsius;
   private bool _hasUnsentDebounce;
   private Task<MugCommandResult>? _activeCommitTask;
   private CancellationTokenSource? _debounceCts;
   private string? _lastError;
   private bool _disposed;



   /// <summary>Creates a coordinator backed by an asynchronous mug write delegate and injectable clock.</summary>
   public TargetAdjustmentCoordinator(
      Func<double, CancellationToken, Task<MugCommandResult>> commitTarget,
      TimeProvider? timeProvider = null,
      TimeSpan? debounceDelay = null)
   {
      _commitTarget = commitTarget ?? throw new ArgumentNullException(nameof(commitTarget));
      _timeProvider = timeProvider ?? TimeProvider.System;
      _debounceDelay = debounceDelay ?? DefaultDebounceDelay;
   }



   /// <summary>Raised whenever optimistic target, error, or commit state changes.</summary>
   public event EventHandler? StateChanged;

   /// <summary>Bluetooth address of the session this coordinator is bound to.</summary>
   public ulong SessionAddress => _sessionAddress;

   /// <summary>Monotonic connection generation of the session this coordinator is bound to.</summary>
   public long SessionGeneration => _sessionGeneration;

   /// <summary>Last target temperature confirmed by the mug.</summary>
   public double? ConfirmedTargetCelsius => _confirmedTargetCelsius;

   /// <summary>Unconfirmed target requested by the user, or null when synchronized.</summary>
   public double? RequestedTargetCelsius => _requestedTargetCelsius;

   /// <summary>Target temperature that should be rendered in the UI right now.</summary>
   public double? EffectiveTargetCelsius => _requestedTargetCelsius ?? _confirmedTargetCelsius;

   /// <summary>Whether an unacknowledged target adjustment is pending or in flight.</summary>
   public bool HasPendingChange => _requestedTargetCelsius is not null;

   /// <summary>Whether a BLE target write is currently executing.</summary>
   public bool IsCommitting => _activeCommitTask is { IsCompleted: false };

   /// <summary>Latest user-facing error from a rejected or failed target write, if any.</summary>
   public string? LastError => _lastError;



   /// <summary>Binds the coordinator to a new connection session and cancels any work from prior sessions.</summary>
   public void ResetForSession(ulong address, long generation, double? confirmedTargetCelsius)
   {
      CancelDebounceTimer();
      _sessionAddress = address;
      _sessionGeneration = generation;
      _confirmedTargetCelsius = confirmedTargetCelsius;
      _requestedTargetCelsius = null;
      _hasUnsentDebounce = false;
      _lastError = null;
      StateChanged?.Invoke(this, EventArgs.Empty);
   }



   /// <summary>Updates the confirmed target for the active session, resetting if the mug or generation changed.</summary>
   public void SyncConfirmedTarget(ulong address, long generation, double? confirmedTargetCelsius)
   {
      if(address != _sessionAddress || generation != _sessionGeneration)
      {
         ResetForSession(address, generation, confirmedTargetCelsius);
         return;
      }

      if(_confirmedTargetCelsius == confirmedTargetCelsius)
      {
         return;
      }

      _confirmedTargetCelsius = confirmedTargetCelsius;
      StateChanged?.Invoke(this, EventArgs.Empty);
   }



   /// <summary>Applies an immediate optimistic step and schedules a debounced write to the mug.</summary>
   public bool Step(int steps, EmberTemperatureUnit unit)
   {
      if(_disposed || _sessionAddress == 0 || steps == 0)
      {
         return false;
      }

      double? baseline = EffectiveTargetCelsius;
      if(baseline is not > 0)
      {
         return false;
      }

      double next = MugDashboardState.StepTargetCelsius(baseline, steps, unit);
      if(Math.Abs(next - baseline.Value) < 0.001)
      {
         return false;
      }

      _requestedTargetCelsius = next;
      _lastError = null;
      _hasUnsentDebounce = true;
      ScheduleDebounce(_sessionAddress, _sessionGeneration);
      StateChanged?.Invoke(this, EventArgs.Empty);
      return true;
   }



   /// <summary>Requests an explicit target (preset, heater-off 0, or resume) superseding any scheduled step.</summary>
   public Task<MugCommandResult> RequestTargetAsync(double targetCelsius)
   {
      if(_disposed || _sessionAddress == 0)
      {
         return Task.FromResult(MugCommandResult.Failure("Connect to a mug before changing target temperature."));
      }

      double normalized = targetCelsius <= 0
         ? 0
         : Math.Clamp(Math.Round(targetCelsius, 2), TemperaturePreset.MinCelsius, TemperaturePreset.MaxCelsius);
      CancelDebounceTimer();
      _hasUnsentDebounce = false;
      _requestedTargetCelsius = normalized;
      _lastError = null;
      StateChanged?.Invoke(this, EventArgs.Empty);
      return EnsureCommitLoopAsync(_sessionAddress, _sessionGeneration);
   }



   /// <summary>Immediately commits an unsent debounced adjustment without duplicating an in-flight write.</summary>
   public Task<MugCommandResult> FlushAsync()
   {
      if(_disposed || !_hasUnsentDebounce || _requestedTargetCelsius is null || _sessionAddress == 0)
      {
         return _activeCommitTask ?? Task.FromResult(MugCommandResult.Success(_confirmedTargetCelsius));
      }

      CancelDebounceTimer();
      _hasUnsentDebounce = false;
      return EnsureCommitLoopAsync(_sessionAddress, _sessionGeneration);
   }



   /// <inheritdoc/>
   public void Dispose()
   {
      if(_disposed)
      {
         return;
      }

      _disposed = true;
      CancelDebounceTimer();
      _requestedTargetCelsius = null;
      _hasUnsentDebounce = false;
   }



   /// <summary>Starts or resets the single debounce timer for the current session.</summary>
   private void ScheduleDebounce(ulong address, long generation)
   {
      CancelDebounceTimer();
      var cts = new CancellationTokenSource();
      _debounceCts = cts;
      _ = RunDebounceAsync(address, generation, cts);
   }



   /// <summary>Waits for the debounce interval using the injectable clock before committing.</summary>
   private async Task RunDebounceAsync(ulong address, long generation, CancellationTokenSource cts)
   {
      try
      {
         await Task.Delay(_debounceDelay, _timeProvider, cts.Token);
      }
      catch(OperationCanceledException)
      {
         return;
      }

      _hasUnsentDebounce = false;
      _ = await EnsureCommitLoopAsync(address, generation);
   }



   /// <summary>Ensures only one serial commit loop runs at a time while always converging to the latest request.</summary>
   private Task<MugCommandResult> EnsureCommitLoopAsync(ulong address, long generation)
   {
      if(_activeCommitTask is { IsCompleted: false } running)
      {
         return running;
      }

      Task<MugCommandResult> task = RunCommitLoopAsync(address, generation);
      _activeCommitTask = task;
      return task;
   }



   /// <summary>Drains latest-wins target requests for one session until synchronized or superseded.</summary>
   private async Task<MugCommandResult> RunCommitLoopAsync(ulong address, long generation)
   {
      var lastResult = MugCommandResult.Success(_confirmedTargetCelsius);
      try
      {
         while(!_disposed
            && _requestedTargetCelsius is { } desired
            && !_hasUnsentDebounce
            && address == _sessionAddress
            && generation == _sessionGeneration)
         {
            lastResult = await _commitTarget(desired, CancellationToken.None);
            if(_disposed || address != _sessionAddress || generation != _sessionGeneration)
            {
               return lastResult;
            }

            if(!lastResult.Succeeded)
            {
               _lastError = lastResult.ErrorMessage ?? "The mug didn’t accept that change. Try again.";
               if(_requestedTargetCelsius is { } failedLatest && Math.Abs(failedLatest - desired) < 0.001 && !_hasUnsentDebounce)
               {
                  _requestedTargetCelsius = null;
               }

               StateChanged?.Invoke(this, EventArgs.Empty);
               return lastResult;
            }

            _confirmedTargetCelsius = lastResult.ConfirmedTargetCelsius ?? desired;
            if(_requestedTargetCelsius is { } latest && Math.Abs(latest - desired) < 0.001 && !_hasUnsentDebounce)
            {
               _requestedTargetCelsius = null;
               StateChanged?.Invoke(this, EventArgs.Empty);
               return lastResult;
            }
         }

         return lastResult;
      }
      finally
      {
         _activeCommitTask = null;
         if(!_disposed)
         {
            StateChanged?.Invoke(this, EventArgs.Empty);
         }
      }
   }



   /// <summary>Cancels and disposes any pending debounce timer.</summary>
   private void CancelDebounceTimer()
   {
      if(_debounceCts is { } cts)
      {
         _debounceCts = null;
         cts.Cancel();
         cts.Dispose();
      }
   }
}

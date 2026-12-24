/*
 * Copyright (c) 2026 James Maes
 * SPDX-License-Identifier: MIT
 */

using PerfectCup.Windows.Core.Bluetooth;
using PerfectCup.Windows.Core.Ember;


namespace PerfectCup.Windows.Core.Mug;

/// <summary>Maintains one independent session per connected mug. Only the active session receives user commands.</summary>
public sealed class MugConnections(EmberMugController initial, AppSettings settings, Func<EmberMugController> createSession) : IAsyncDisposable
{
   private readonly List<EmberMugController> _others = [];
   private readonly HashSet<ulong> _paused = [];
   private readonly SemaphoreSlim _gate = new(1, 1);
   private readonly Lock _pollLock = new();
   private readonly CancellationTokenSource _shutdown = new();
   private CancellationTokenSource? _activePollCts;



   /// <summary>Raised when the controls need to bind to a different mug or the list changes.</summary>
   public event EventHandler? Changed;



   /// <summary>Session shown in the foreground, including while disconnected.</summary>
   public EmberMugController Active { get; private set; } = initial;



   /// <summary>Live sessions in display order.</summary>
   public IEnumerable<EmberMugController> Connected => _others.Prepend(Active).Where(session => session.IsConnected);



   /// <summary>Builds the deduplicated list of connected, paired, discovered, and remembered mugs for quick tray switching.</summary>
   public IReadOnlyList<MugSwitchOption> GetSwitchableDevices()
   {
      var options = new List<MugSwitchOption>();
      var seen = new HashSet<ulong>();

      foreach(EmberMugController session in Connected.Where(item => item.ConnectedAddress != 0 && seen.Add(item.ConnectedAddress)))
      {
         options.Add(BuildConnectedOption(session));
      }

      foreach(DiscoveredMug mug in Active.DiscoveredMugs)
      {
         if(mug.BluetoothAddress == 0 || !seen.Add(mug.BluetoothAddress))
         {
            continue;
         }

         options.Add(BuildDiscoveredOption(mug));
      }

      if(!Active.IsSimulated)
      {
         foreach(KeyValuePair<ulong, string> saved in settings.MugNames
            .OrderByDescending(entry => entry.Key == settings.LastDeviceAddress)
            .ThenBy(entry => string.IsNullOrWhiteSpace(entry.Value))
            .ThenBy(entry => entry.Value.Trim(), StringComparer.OrdinalIgnoreCase))
         {
            if(saved.Key == 0 || !seen.Add(saved.Key))
            {
               continue;
            }

            string name = string.IsNullOrWhiteSpace(saved.Value)
               ? EmberProtocolCodec.FormatBluetoothAddress(saved.Key)
               : saved.Value.Trim();
            options.Add(new MugSwitchOption(saved.Key, name, "Saved", IsActive: false, IsConnected: false, IsSimulated: false));
         }
      }

      return DisambiguateNames(options);
   }



   /// <summary>Queries Windows-paired mugs into the active session so the tray switcher stays fresh without starting a BLE scan.</summary>
   public async Task RefreshPairedDevicesAsync(CancellationToken cancellationToken = default)
   {
      int before = Active.DiscoveredMugs.Count;
      _ = await Active.LoadPairedDevicesAsync(cancellationToken);
      if(Active.DiscoveredMugs.Count != before)
      {
         Changed?.Invoke(this, EventArgs.Empty);
      }
   }



   /// <summary>Formats a live connected session row for the device switcher.</summary>
   private MugSwitchOption BuildConnectedOption(EmberMugController session)
   {
      bool isActive = session == Active;
      string status = isActive
         ? (session.IsSimulated ? "Demo · Monitoring" : "Monitoring")
         : "Connected";
      string detail = !session.TrayStatus.IsEmpty && session.CurrentTempCelsius is not null
         ? $"{status} · {session.CurrentTempDisplay}"
         : status;
      return new MugSwitchOption(
         session.ConnectedAddress,
         session.ConsistentMugName,
         detail,
         IsActive: isActive,
         IsConnected: true,
         IsSimulated: session.IsSimulated);
   }



   /// <summary>Formats a paired or nearby discovered mug row for the device switcher.</summary>
   private MugSwitchOption BuildDiscoveredOption(DiscoveredMug mug)
   {
      string? remembered = settings.MugNames.TryGetValue(mug.BluetoothAddress, out string? savedName)
         && !string.IsNullOrWhiteSpace(savedName)
         ? savedName.Trim()
         : null;
      string name = remembered ?? MugDashboardState.ConsistentMugName("", mug.LocalName, mug.ModelInfo);
      string state = mug.IsPaired ? "Paired" : "Nearby";
      string detail = mug.ModelInfo.Model != EmberDeviceModel.Unknown
         && !string.Equals(name, mug.ModelInfo.DisplayName, StringComparison.OrdinalIgnoreCase)
         ? $"{state} · {mug.ModelInfo.DisplayName}"
         : state;
      return new MugSwitchOption(
         mug.BluetoothAddress,
         name,
         detail,
         IsActive: false,
         IsConnected: false,
         IsSimulated: Active.IsSimulated);
   }



   /// <summary>Appends the trailing Bluetooth address suffix when multiple mugs share the same display name.</summary>
   private static List<MugSwitchOption> DisambiguateNames(List<MugSwitchOption> options)
   {
      var duplicateNames = options
         .GroupBy(item => item.Name, StringComparer.OrdinalIgnoreCase)
         .Where(group => group.Count() > 1)
         .Select(group => group.Key)
         .ToHashSet(StringComparer.OrdinalIgnoreCase);

      if(duplicateNames.Count == 0)
      {
         return options;
      }

      for(int index = 0; index < options.Count; index++)
      {
         MugSwitchOption item = options[index];
         if(duplicateNames.Contains(item.Name))
         {
            string addressText = EmberProtocolCodec.FormatBluetoothAddress(item.BluetoothAddress);
            options[index] = item with { Name = $"{item.Name} · {addressText[^5..]}" };
         }
      }

      return options;
   }



   /// <summary>Refreshes live sessions and retries Windows-paired mugs even after a cold start or failed attempt.</summary>
   public async Task PollAsync()
   {
      if(!await _gate.WaitAsync(0))
      {
         return;
      }

      using var pollCts = CancellationTokenSource.CreateLinkedTokenSource(_shutdown.Token);
      SetActivePollCts(pollCts);
      CancellationToken token = pollCts.Token;
      try
      {
         foreach(EmberMugController session in Connected.ToArray())
         {
            await session.RefreshAllCharacteristicsAsync(token);
         }

         if(Active.IsSimulated || Active.IsScanning)
         {
            return;
         }

         foreach(EmberMugController session in _others.Where(item => !item.IsConnected).ToArray())
         {
            _others.Remove(session);
            await session.DisposeAsync();
            Changed?.Invoke(this, EventArgs.Empty);
         }

         if(!Active.IsConnected && _others.Count > 0)
         {
            await ActivateAsync(_others[0]);
         }

         if(!settings.ConnectMultipleMugs)
         {
            await CloseOthersAsync();
         }

         if(!settings.AutoReconnect || (Active.IsConnected && !settings.ConnectMultipleMugs))
         {
            return;
         }

         await ConnectPairedAsync(token);
      }
      catch(OperationCanceledException) when(token.IsCancellationRequested)
      {
         // Normal shutdown or preempted by an explicit user command.
      }
      finally
      {
         SetActivePollCts(null);
         _gate.Release();
      }
   }



   /// <summary>Updates the active poll cancellation source under lock.</summary>
   private void SetActivePollCts(CancellationTokenSource? cts)
   {
      lock(_pollLock)
      {
         _activePollCts = cts;
      }
   }



   /// <summary>Tries available candidates with a bounded wait per mug.</summary>
   private async Task ConnectPairedAsync(CancellationToken token)
   {
      // Discovery rows can outlive a Windows pairing. Only use this fresh enumeration.
      IReadOnlyList<DiscoveredMug> paired = await Active.LoadPairedDevicesAsync(token);
      foreach(DiscoveredMug mug in paired.DistinctBy(item => item.BluetoothAddress)
         .OrderByDescending(item => item.BluetoothAddress == settings.LastDeviceAddress))
      {
         ulong address = mug.BluetoothAddress;
         if(!settings.AutoReconnect || Active.IsScanning || (Active.IsConnected && !settings.ConnectMultipleMugs))
         {
            break;
         }

         if(_paused.Contains(address) || Connected.Any(item => item.ConnectedAddress == address))
         {
            continue;
         }

         using var attempt = CancellationTokenSource.CreateLinkedTokenSource(token);
         attempt.CancelAfter(TimeSpan.FromSeconds(20));
         EmberMugController session = Active.IsConnected ? createSession() : Active;
         try
         {
            await session.ConnectAsync(address, remember: session == Active, attempt.Token);
         }
         catch(OperationCanceledException) when(!token.IsCancellationRequested)
         {
            await session.DisconnectAsync(cancellationToken: token);
         }
         finally
         {
            if(session != Active)
            {
               if(session.IsConnected)
               {
                  _others.Add(session);
                  Changed?.Invoke(this, EventArgs.Empty);
               }
               else
               {
                  await session.DisposeAsync();
               }
            }
         }
      }
   }



   /// <summary>Switches to an open session without dropping it or starts a manual connection.</summary>
   public async Task ConnectAsync(ulong address)
   {
      CancelActivePoll();
      await _gate.WaitAsync(_shutdown.Token);
      try
      {
         _paused.Remove(address);
         EmberMugController? existing = Connected.FirstOrDefault(session => session.ConnectedAddress == address);
         if(existing is not null)
         {
            if(existing != Active)
            {
               await ActivateAsync(existing);
            }
         }
         else if(Active.IsConnected && settings.ConnectMultipleMugs && !Active.IsSimulated)
         {
            EmberMugController session = createSession();
            await session.ConnectAsync(address, remember: false, _shutdown.Token);
            if(session.IsConnected)
            {
               await ActivateAsync(session);
            }
            else
            {
               Active.StatusMessage = session.StatusMessage;
               await session.DisposeAsync();
            }
         }
         else
         {
            await Active.ConnectAsync(address, _shutdown.Token);
         }
      }
      finally
      {
         _gate.Release();
      }
   }



   /// <summary>Honors an explicit disconnect until manual reconnection or the next app launch.</summary>
   public async Task DisconnectAsync()
   {
      CancelActivePoll();
      EmberMugController requested = Active;
      await _gate.WaitAsync(_shutdown.Token);
      try
      {
         _paused.Add(requested.ConnectedAddress);
         await requested.DisconnectAsync(cancellationToken: _shutdown.Token);
         if(_others.FirstOrDefault(item => item.IsConnected) is { } next)
         {
            await ActivateAsync(next);
         }
      }
      finally
      {
         _gate.Release();
      }
   }



   /// <summary>Closes physical sessions before entering the demo, then resumes discovery on return.</summary>
   public async Task SwitchTransportAsync(IEmberBluetoothTransport transport)
   {
      CancelActivePoll();
      await _gate.WaitAsync(_shutdown.Token);
      try
      {
         await CloseOthersAsync();
         await Active.SwitchTransportAsync(transport, _shutdown.Token);
         if(Active.IsSimulated)
         {
            await Active.ConnectAsync(SimulatedEmberTransport.DefaultAddress, _shutdown.Token);
         }
      }
      finally
      {
         _gate.Release();
      }

      await PollAsync();
   }



   /// <summary>Cancels any in-flight background poll so manual user actions execute immediately.</summary>
   private void CancelActivePoll()
   {
      lock(_pollLock)
      {
         _activePollCts?.Cancel();
      }
   }



   /// <inheritdoc/>
   public async ValueTask DisposeAsync()
   {
      await _shutdown.CancelAsync();
      await _gate.WaitAsync();
      await CloseOthersAsync();
      await Active.DisposeAsync();
      _gate.Dispose();
      _shutdown.Dispose();
   }



   /// <summary>Moves foreground controls and preference to a live session.</summary>
   private async Task ActivateAsync(EmberMugController session)
   {
      _others.Remove(session);
      EmberMugController previous = Active;
      Active = session;
      if(previous.IsConnected)
      {
         _others.Add(previous);
      }
      else
      {
         await previous.DisposeAsync();
      }

      Active.RememberActiveMug();
      Changed?.Invoke(this, EventArgs.Empty);
      await Active.LoadPairedDevicesAsync();
   }



   /// <summary>Releases extra Bluetooth handles when multiple connections are disabled.</summary>
   private async Task CloseOthersAsync()
   {
      if(_others.Count == 0)
      {
         return;
      }

      foreach(EmberMugController session in _others)
      {
         await session.DisposeAsync();
      }

      _others.Clear();
      Changed?.Invoke(this, EventArgs.Empty);
   }
}

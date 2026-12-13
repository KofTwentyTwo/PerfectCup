/*
 * Copyright (c) 2026 James Maes
 * SPDX-License-Identifier: MIT
 */

using System.Buffers.Binary;
using System.Text;
using PerfectCup.Windows.Core.Ember;


namespace PerfectCup.Windows.Core.Bluetooth;

/// <summary>
/// Deterministic in-memory Ember Mug 2 (14oz) simulator implementing <see cref="IEmberBluetoothTransport"/>.
/// Used for offline inspection, demo mode, and end-to-end UI tests without physical Bluetooth hardware.
/// </summary>
public sealed class SimulatedEmberTransport : IEmberBluetoothTransport
{
   /// <summary>Fixed synthetic Bluetooth address advertised by the simulated mug.</summary>
   public const ulong DefaultAddress = 0xE8B4C8001402UL;

   private readonly TimeProvider _timeProvider;
   private readonly Dictionary<Guid, byte[]> _characteristics;
   private bool _isPaired = true;



   /// <summary>Creates a simulated Ember Mug 2 with realistic starting telemetry.</summary>
   public SimulatedEmberTransport(TimeProvider? timeProvider = null)
   {
      _timeProvider = timeProvider ?? TimeProvider.System;
      _characteristics = CreateInitialCharacteristics(_timeProvider.GetLocalNow());
   }



   /// <inheritdoc/>
   public event EventHandler<DiscoveredMugEventArgs>? DeviceDiscovered;

   /// <inheritdoc/>
   public event EventHandler<CharacteristicNotificationEventArgs>? CharacteristicNotified;

   /// <inheritdoc/>
   public event EventHandler<ConnectionLostEventArgs>? ConnectionLost;

   /// <inheritdoc/>
   public event EventHandler<ScanStoppedEventArgs>? ScanStopped;

   /// <inheritdoc/>
   public bool IsScanning { get; private set; }

   /// <inheritdoc/>
   public bool IsConnected { get; private set; }



   /// <inheritdoc/>
   public Task<IReadOnlyList<DiscoveredMug>> GetPairedDevicesAsync(CancellationToken cancellationToken = default)
   {
      cancellationToken.ThrowIfCancellationRequested();
      IReadOnlyList<DiscoveredMug> list = _isPaired ? [CreateDiscoveredMug()] : [];
      return Task.FromResult(list);
   }



   /// <inheritdoc/>
   public Task StartScanningAsync(CancellationToken cancellationToken = default)
   {
      cancellationToken.ThrowIfCancellationRequested();
      IsScanning = true;
      DeviceDiscovered?.Invoke(this, new DiscoveredMugEventArgs(CreateDiscoveredMug()));
      return Task.CompletedTask;
   }



   /// <inheritdoc/>
   public Task StopScanningAsync(CancellationToken cancellationToken = default)
   {
      cancellationToken.ThrowIfCancellationRequested();
      IsScanning = false;
      return Task.CompletedTask;
   }



   /// <inheritdoc/>
   public Task<bool> PairAsync(ulong bluetoothAddress, CancellationToken cancellationToken = default)
   {
      cancellationToken.ThrowIfCancellationRequested();
      if(bluetoothAddress != DefaultAddress)
      {
         return Task.FromResult(false);
      }

      _isPaired = true;
      return Task.FromResult(true);
   }



   /// <inheritdoc/>
   public Task ConnectAsync(ulong bluetoothAddress, CancellationToken cancellationToken = default)
   {
      cancellationToken.ThrowIfCancellationRequested();
      if(bluetoothAddress != DefaultAddress)
      {
         throw new InvalidOperationException($"Simulated Ember mug {EmberProtocolCodec.FormatBluetoothAddress(bluetoothAddress)} not found.");
      }

      IsConnected = true;
      return Task.CompletedTask;
   }



   /// <inheritdoc/>
   public Task DisconnectAsync(CancellationToken cancellationToken = default)
   {
      cancellationToken.ThrowIfCancellationRequested();
      IsConnected = false;
      return Task.CompletedTask;
   }



   /// <inheritdoc/>
   public Task<IReadOnlyList<GattCharacteristicSnapshot>> ReadAllCharacteristicsAsync(CancellationToken cancellationToken = default)
   {
      cancellationToken.ThrowIfCancellationRequested();
      EnsureConnected();

      DateTimeOffset now = _timeProvider.GetUtcNow();
      EmberTemperatureUnit unit = EmberProtocolCodec.DecodeTemperatureUnit(_characteristics[EmberUuids.TemperatureUnit])
         ?? EmberTemperatureUnit.Celsius;

      var snapshots = new List<GattCharacteristicSnapshot>(_characteristics.Count);
      foreach(KeyValuePair<Guid, byte[]> entry in _characteristics)
      {
         byte[] copy = [.. entry.Value];
         snapshots.Add(new GattCharacteristicSnapshot(
            EmberUuids.StandardService,
            entry.Key,
            EmberUuids.GetCharacteristicName(entry.Key),
            GetPropertiesLabel(entry.Key),
            copy,
            EmberProtocolCodec.FormatHex(copy),
            EmberProtocolCodec.DescribeCharacteristicValue(entry.Key, copy, unit),
            ReadError: null,
            UpdatedUtc: now));
      }

      return Task.FromResult<IReadOnlyList<GattCharacteristicSnapshot>>(snapshots);
   }



   /// <inheritdoc/>
   public Task<byte[]?> ReadCharacteristicAsync(Guid characteristicUuid, CancellationToken cancellationToken = default)
   {
      cancellationToken.ThrowIfCancellationRequested();
      EnsureConnected();
      byte[]? copy = _characteristics.TryGetValue(characteristicUuid, out byte[]? data) ? [.. data] : null;
      return Task.FromResult(copy);
   }



   /// <inheritdoc/>
   public Task WriteCharacteristicAsync(Guid characteristicUuid, byte[] payload, CancellationToken cancellationToken = default)
   {
      cancellationToken.ThrowIfCancellationRequested();
      ArgumentNullException.ThrowIfNull(payload);
      EnsureConnected();

      _characteristics[characteristicUuid] = [.. payload];
      if(characteristicUuid == EmberUuids.TargetTemperature)
      {
         UpdateSimulatedLiquidState();
         EmitPushEvent(EmberPushEventKind.TargetTemperatureChanged);
         EmitPushEvent(EmberPushEventKind.LiquidStateChanged);
      }

      return Task.CompletedTask;
   }



   /// <summary>Advances the simulated mug temperature toward its target and emits push notifications.</summary>
   public void SimulateThermalStep(double deltaCelsius = 0.5)
   {
      if(!IsConnected)
      {
         return;
      }

      double current = EmberProtocolCodec.DecodeTemperatureCelsius(_characteristics[EmberUuids.CurrentTemperature]) ?? 55.0;
      double target = EmberProtocolCodec.DecodeTemperatureCelsius(_characteristics[EmberUuids.TargetTemperature]) ?? 55.0;
      if(target == 0)
      {
         current = Math.Max(22.0, current - Math.Abs(deltaCelsius));
      }
      else if(current < target)
      {
         current = Math.Min(target, current + Math.Abs(deltaCelsius));
      }
      else if(current > target)
      {
         current = Math.Max(target, current - Math.Abs(deltaCelsius));
      }

      byte[] encoded = new byte[2];
      BinaryPrimitives.WriteUInt16LittleEndian(encoded, (ushort)Math.Round(current * 100.0, MidpointRounding.AwayFromZero));
      _characteristics[EmberUuids.CurrentTemperature] = encoded;
      UpdateSimulatedLiquidState();
      EmitPushEvent(EmberPushEventKind.DrinkTemperatureChanged);
      EmitPushEvent(EmberPushEventKind.LiquidStateChanged);
   }



   /// <summary>Simulates an unexpected BLE disconnect from the mug.</summary>
   public void SimulateConnectionDrop(string reason = "Simulated link loss")
   {
      if(!IsConnected)
      {
         return;
      }

      IsConnected = false;
      ConnectionLost?.Invoke(this, new ConnectionLostEventArgs(reason));
   }



   /// <summary>Simulates the OS stopping an active BLE scan (for example, Bluetooth radio turned off).</summary>
   public void SimulateScanStopped(string reason = "Bluetooth radio unavailable.", bool isError = true)
   {
      IsScanning = false;
      ScanStopped?.Invoke(this, new ScanStoppedEventArgs(reason, isError));
   }



   /// <inheritdoc/>
   public ValueTask DisposeAsync()
   {
      IsScanning = false;
      IsConnected = false;
      return ValueTask.CompletedTask;
   }



   /// <summary>Creates the advertised discovery record for the simulated mug.</summary>
   private DiscoveredMug CreateDiscoveredMug()
   {
      byte[] manufacturerBytes = [0x01, 0x02, 0x02, 0x01];
      return new DiscoveredMug(
         DefaultAddress,
         "Ember Ceramic Mug",
         Rssi: -54,
         IsPaired: _isPaired,
         ModelInfo: EmberProtocolCodec.DecodeModelInfo(EmberUuids.EmberCompanyId, manufacturerBytes, [EmberUuids.StandardService], "Ember Ceramic Mug"),
         ServiceUuids: [EmberUuids.StandardService],
         ManufacturerCompanyId: EmberUuids.EmberCompanyId,
         ManufacturerDataHex: EmberProtocolCodec.FormatHex(manufacturerBytes),
         LastSeenUtc: _timeProvider.GetUtcNow());
   }



   /// <summary>Recomputes liquid state from current and target temperatures.</summary>
   private void UpdateSimulatedLiquidState()
   {
      double current = EmberProtocolCodec.DecodeTemperatureCelsius(_characteristics[EmberUuids.CurrentTemperature]) ?? 55.0;
      double target = EmberProtocolCodec.DecodeTemperatureCelsius(_characteristics[EmberUuids.TargetTemperature]) ?? 55.0;
      EmberLiquidState state;
      if(target == 0)
      {
         state = EmberLiquidState.WarmNoTempControl;
      }
      else if(Math.Abs(current - target) <= 0.25)
      {
         state = EmberLiquidState.TargetTemperature;
      }
      else
      {
         state = current < target ? EmberLiquidState.Heating : EmberLiquidState.Cooling;
      }

      _characteristics[EmberUuids.LiquidState] = [(byte)state];
   }



   /// <summary>Raises a push event notification on characteristic 0x0012.</summary>
   private void EmitPushEvent(EmberPushEventKind kind)
   {
      byte[] payload = [(byte)kind];
      _characteristics[EmberUuids.PushEvent] = payload;
      CharacteristicNotified?.Invoke(
         this,
         new CharacteristicNotificationEventArgs(new EmberCharacteristicNotification(EmberUuids.PushEvent, payload, _timeProvider.GetUtcNow())));
   }



   /// <summary>Throws if a GATT operation is attempted while disconnected.</summary>
   private void EnsureConnected()
   {
      if(!IsConnected)
      {
         throw new InvalidOperationException("Not connected to the simulated Ember mug.");
      }
   }



   /// <summary>Populates initial GATT characteristic values matching an Ember Mug 2 (14oz).</summary>
   private static Dictionary<Guid, byte[]> CreateInitialCharacteristics(DateTimeOffset now)
   {
      byte[] currentTemp = new byte[2];
      BinaryPrimitives.WriteUInt16LittleEndian(currentTemp, 5650);
      byte[] targetTemp = new byte[2];
      BinaryPrimitives.WriteUInt16LittleEndian(targetTemp, 5750);
      byte[] battery = [86, 1, 0x7E, 0x0E];
      byte[] firmware = new byte[6];
      BinaryPrimitives.WriteUInt16LittleEndian(firmware.AsSpan(0, 2), 380);
      BinaryPrimitives.WriteUInt16LittleEndian(firmware.AsSpan(2, 2), 14);
      BinaryPrimitives.WriteUInt16LittleEndian(firmware.AsSpan(4, 2), 21);
      byte[] mugId = [0x11, 0x22, 0x33, 0x44, 0x55, 0x66, (byte)'-', .. Encoding.UTF8.GetBytes("CM19P-SIM0001")];

      return new Dictionary<Guid, byte[]>
      {
         [EmberUuids.MugName] = Encoding.UTF8.GetBytes("Desk Mug"),
         [EmberUuids.CurrentTemperature] = currentTemp,
         [EmberUuids.TargetTemperature] = targetTemp,
         [EmberUuids.TemperatureUnit] = [(byte)EmberTemperatureUnit.Fahrenheit],
         [EmberUuids.LiquidLevel] = [24],
         [EmberUuids.DateTimeAndZone] = EmberProtocolCodec.EncodeDateTimeZone(now),
         [EmberUuids.Battery] = battery,
         [EmberUuids.LiquidState] = [(byte)EmberLiquidState.Heating],
         [EmberUuids.Firmware] = firmware,
         [EmberUuids.MugId] = mugId,
         [EmberUuids.Dsk] = [0x44, 0x53, 0x4B, 0x2D, 0x53, 0x49, 0x4D, 0x30],
         [EmberUuids.Udsk] = EmberProtocolCodec.EncodeUdsk("SIMULATED-UDSK"),
         [EmberUuids.PushEvent] = [(byte)EmberPushEventKind.DrinkTemperatureChanged],
         [EmberUuids.LedColor] = [0xE0, 0x5A, 0x1E, 0xFF],
      };
   }



   /// <summary>Returns a characteristic property flag string matching real Ember hardware.</summary>
   private static string GetPropertiesLabel(Guid uuid) => EmberUuids.TryGetCharacteristicKind(uuid) switch
   {
      EmberCharacteristicKind.MugName
         or EmberCharacteristicKind.TargetTemperature
         or EmberCharacteristicKind.TemperatureUnit
         or EmberCharacteristicKind.DateTimeAndZone
         or EmberCharacteristicKind.Udsk
         or EmberCharacteristicKind.LedColor => "Read, Write",
      EmberCharacteristicKind.PushEvent => "Read, Notify",
      _ => "Read",
   };
}

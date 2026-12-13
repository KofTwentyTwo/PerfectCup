/*
 * Copyright (c) 2026 James Maes
 * SPDX-License-Identifier: MIT
 */

using System.Diagnostics.CodeAnalysis;
using System.Runtime.InteropServices.WindowsRuntime;
using Windows.Devices.Bluetooth;
using Windows.Devices.Bluetooth.Advertisement;
using Windows.Devices.Bluetooth.GenericAttributeProfile;
using Windows.Devices.Enumeration;
using Windows.Storage.Streams;


namespace PerfectCup.Windows.Cli;

/// <summary>
/// Thin headless WinRT Bluetooth Low Energy transport for the CLI executable.
/// </summary>
[ExcludeFromCodeCoverage(Justification = "Thin WinRT BLE adapter requiring a physical Bluetooth radio; CLI logic is tested at 100% coverage through IEmberBluetoothTransport.")]
internal sealed class CliBluetoothTransport : IEmberBluetoothTransport
{
   private readonly Dictionary<Guid, GattCharacteristic> _characteristicsByUuid = [];
   private readonly List<GattDeviceService> _openServices = [];
   private BluetoothLEAdvertisementWatcher? _watcher;
   private BluetoothLEDevice? _device;



   /// <inheritdoc/>
   public event EventHandler<DiscoveredMugEventArgs>? DeviceDiscovered;

   /// <inheritdoc/>
   public event EventHandler<CharacteristicNotificationEventArgs>? CharacteristicNotified
   {
      add { }
      remove { }
   }

   /// <inheritdoc/>
   public event EventHandler<ConnectionLostEventArgs>? ConnectionLost
   {
      add { }
      remove { }
   }

   /// <inheritdoc/>
   public event EventHandler<ScanStoppedEventArgs>? ScanStopped
   {
      add { }
      remove { }
   }

   /// <inheritdoc/>
   public bool IsScanning { get; private set; }

   /// <inheritdoc/>
   public bool IsConnected => _device is { ConnectionStatus: BluetoothConnectionStatus.Connected };



   /// <inheritdoc/>
   public async Task<IReadOnlyList<DiscoveredMug>> GetPairedDevicesAsync(CancellationToken cancellationToken = default)
   {
      string selector = BluetoothLEDevice.GetDeviceSelectorFromPairingState(pairingState: true);
      DeviceInformationCollection pairedDevices = await DeviceInformation.FindAllAsync(selector).AsTask(cancellationToken);
      var results = new List<DiscoveredMug>();

      foreach(DeviceInformation deviceInfo in pairedDevices)
      {
         cancellationToken.ThrowIfCancellationRequested();
         if(!deviceInfo.Name.Contains("Ember", StringComparison.OrdinalIgnoreCase))
         {
            continue;
         }

         using BluetoothLEDevice? ble = await BluetoothLEDevice.FromIdAsync(deviceInfo.Id).AsTask(cancellationToken);
         if(ble is null)
         {
            continue;
         }

         EmberModelInfo model = EmberProtocolCodec.DecodeModelInfo(null, [], [], ble.Name);
         results.Add(new DiscoveredMug(ble.BluetoothAddress, ble.Name, 0, true, model, [], null, "", DateTimeOffset.UtcNow));
      }

      return results;
   }



   /// <inheritdoc/>
   public async Task StartScanningAsync(CancellationToken cancellationToken = default)
   {
      cancellationToken.ThrowIfCancellationRequested();
      BluetoothAdapter? adapter = await BluetoothAdapter.GetDefaultAsync().AsTask(cancellationToken);
      if(adapter is null)
      {
         throw new InvalidOperationException("No Bluetooth adapter was found on this PC.");
      }

      var watcher = new BluetoothLEAdvertisementWatcher
      {
         ScanningMode = BluetoothLEScanningMode.Active,
      };
      if(OperatingSystem.IsWindowsVersionAtLeast(10, 0, 19041))
      {
         watcher.AllowExtendedAdvertisements = true;
      }
      watcher.Received += OnAdvertisementReceived;
      _watcher = watcher;
      IsScanning = true;
      watcher.Start();
   }



   /// <inheritdoc/>
   public Task StopScanningAsync(CancellationToken cancellationToken = default)
   {
      cancellationToken.ThrowIfCancellationRequested();
      if(_watcher is not null)
      {
         _watcher.Received -= OnAdvertisementReceived;
         _watcher.Stop();
         _watcher = null;
      }

      IsScanning = false;
      return Task.CompletedTask;
   }



   /// <inheritdoc/>
   public async Task<bool> PairAsync(ulong bluetoothAddress, CancellationToken cancellationToken = default)
   {
      using BluetoothLEDevice? device = await BluetoothLEDevice.FromBluetoothAddressAsync(bluetoothAddress).AsTask(cancellationToken);
      if(device is null)
      {
         return false;
      }

      DevicePairingResult result = await device.DeviceInformation.Pairing.PairAsync().AsTask(cancellationToken);
      return result.Status is DevicePairingResultStatus.Paired or DevicePairingResultStatus.AlreadyPaired;
   }



   /// <inheritdoc/>
   public async Task ConnectAsync(ulong bluetoothAddress, CancellationToken cancellationToken = default)
   {
      await DisconnectAsync(cancellationToken);
      BluetoothLEDevice? device = await BluetoothLEDevice.FromBluetoothAddressAsync(bluetoothAddress).AsTask(cancellationToken);
      if(device is null)
      {
         throw new InvalidOperationException($"Bluetooth device {EmberProtocolCodec.FormatBluetoothAddress(bluetoothAddress)} could not be opened.");
      }

      _device = device;
      GattDeviceServicesResult servicesResult = await _device.GetGattServicesAsync(BluetoothCacheMode.Uncached).AsTask(cancellationToken);
      if(servicesResult.Status != GattCommunicationStatus.Success)
      {
         throw new InvalidOperationException($"GATT discovery failed: {servicesResult.Status}.");
      }

      foreach(GattDeviceService service in servicesResult.Services)
      {
         _openServices.Add(service);
         GattCharacteristicsResult charsResult = await service.GetCharacteristicsAsync(BluetoothCacheMode.Uncached).AsTask(cancellationToken);
         if(charsResult.Status != GattCommunicationStatus.Success)
         {
            continue;
         }

         foreach(GattCharacteristic characteristic in charsResult.Characteristics)
         {
            _characteristicsByUuid[characteristic.Uuid] = characteristic;
         }
      }
   }



   /// <inheritdoc/>
   public Task DisconnectAsync(CancellationToken cancellationToken = default)
   {
      _characteristicsByUuid.Clear();
      foreach(GattDeviceService service in _openServices)
      {
         service.Dispose();
      }

      _openServices.Clear();
      _device?.Dispose();
      _device = null;
      return Task.CompletedTask;
   }



   /// <inheritdoc/>
   public async Task<IReadOnlyList<GattCharacteristicSnapshot>> ReadAllCharacteristicsAsync(CancellationToken cancellationToken = default)
   {
      var snapshots = new List<GattCharacteristicSnapshot>(_characteristicsByUuid.Count);
      foreach(GattCharacteristic characteristic in _characteristicsByUuid.Values)
      {
         if(!characteristic.CharacteristicProperties.HasFlag(GattCharacteristicProperties.Read))
         {
            continue;
         }

         GattReadResult result = await characteristic.ReadValueAsync(BluetoothCacheMode.Uncached).AsTask(cancellationToken);
         byte[] raw = result.Status == GattCommunicationStatus.Success ? ReadBufferBytes(result.Value) : [];
         snapshots.Add(new GattCharacteristicSnapshot(
            characteristic.Service.Uuid,
            characteristic.Uuid,
            EmberUuids.GetCharacteristicName(characteristic.Uuid),
            characteristic.CharacteristicProperties.ToString(),
            raw,
            EmberProtocolCodec.FormatHex(raw),
            EmberProtocolCodec.DescribeCharacteristicValue(characteristic.Uuid, raw),
            result.Status == GattCommunicationStatus.Success ? null : $"GATT {result.Status}",
            DateTimeOffset.UtcNow));
      }

      return snapshots;
   }



   /// <inheritdoc/>
   public async Task<byte[]?> ReadCharacteristicAsync(Guid characteristicUuid, CancellationToken cancellationToken = default)
   {
      if(!_characteristicsByUuid.TryGetValue(characteristicUuid, out GattCharacteristic? characteristic))
      {
         return null;
      }

      GattReadResult result = await characteristic.ReadValueAsync(BluetoothCacheMode.Uncached).AsTask(cancellationToken);
      return result.Status == GattCommunicationStatus.Success ? ReadBufferBytes(result.Value) : null;
   }



   /// <inheritdoc/>
   public async Task WriteCharacteristicAsync(Guid characteristicUuid, byte[] payload, CancellationToken cancellationToken = default)
   {
      if(!_characteristicsByUuid.TryGetValue(characteristicUuid, out GattCharacteristic? characteristic))
      {
         throw new InvalidOperationException($"Characteristic {EmberUuids.GetCharacteristicName(characteristicUuid)} not found.");
      }

      GattCommunicationStatus status = await characteristic.WriteValueAsync(payload.AsBuffer(), GattWriteOption.WriteWithResponse).AsTask(cancellationToken);
      if(status != GattCommunicationStatus.Success)
      {
         throw new InvalidOperationException($"GATT write failed ({status}).");
      }
   }



   /// <inheritdoc/>
   public async ValueTask DisposeAsync()
   {
      await StopScanningAsync();
      await DisconnectAsync();
   }



   /// <summary>Filters BLE advertisements for Ember mugs and notifies listeners.</summary>
   private void OnAdvertisementReceived(BluetoothLEAdvertisementWatcher sender, BluetoothLEAdvertisementReceivedEventArgs args)
   {
      List<Guid> services = [.. args.Advertisement.ServiceUuids];
      string name = args.Advertisement.LocalName ?? "";
      bool hasEmberService = services.Any(EmberUuids.IsEmberService);
      if(!hasEmberService && !name.Contains("Ember", StringComparison.OrdinalIgnoreCase))
      {
         return;
      }

      EmberModelInfo model = EmberProtocolCodec.DecodeModelInfo(null, [], services, name);
      DeviceDiscovered?.Invoke(this, new DiscoveredMugEventArgs(
         new DiscoveredMug(args.BluetoothAddress, name, args.RawSignalStrengthInDBm, false, model, services, null, "", DateTimeOffset.UtcNow)));
   }



   /// <summary>Copies raw bytes out of a WinRT <see cref="IBuffer"/>.</summary>
   private static byte[] ReadBufferBytes(IBuffer? buffer)
   {
      if(buffer is null || buffer.Length == 0)
      {
         return [];
      }

      byte[] bytes = new byte[buffer.Length];
      using var reader = DataReader.FromBuffer(buffer);
      reader.ReadBytes(bytes);
      return bytes;
   }
}

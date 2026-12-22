/*
 * Copyright (c) 2026 James Maes
 * SPDX-License-Identifier: MIT
 */

namespace PerfectCup.Windows.Core.Bluetooth;

/// <summary>
/// Platform-independent Bluetooth Low Energy transport used by <see cref="Mug.EmberMugController"/>.
/// Implemented by WinRT Bluetooth on Windows and by simulated or fake transports in tests and demo mode.
/// </summary>
public interface IEmberBluetoothTransport : IAsyncDisposable
{
   /// <summary>Raised whenever an Ember BLE advertisement is observed while scanning.</summary>
   event EventHandler<DiscoveredMugEventArgs>? DeviceDiscovered;

   /// <summary>Raised whenever a subscribed GATT characteristic sends a notification.</summary>
   event EventHandler<CharacteristicNotificationEventArgs>? CharacteristicNotified;

   /// <summary>Raised when an active GATT connection drops unexpectedly.</summary>
   event EventHandler<ConnectionLostEventArgs>? ConnectionLost;

   /// <summary>Raised when the OS or transport stops an active BLE scan (for example, when the radio is unavailable).</summary>
   event EventHandler<ScanStoppedEventArgs>? ScanStopped;

   /// <summary>Whether the transport is actively scanning for advertisements.</summary>
   bool IsScanning { get; }

   /// <summary>Whether a GATT session is currently open.</summary>
   bool IsConnected { get; }



   /// <summary>Lists Ember devices already paired in Windows Bluetooth settings.</summary>
   Task<IReadOnlyList<DiscoveredMug>> GetPairedDevicesAsync(CancellationToken cancellationToken = default);



   /// <summary>Starts listening for nearby Ember BLE advertisements.</summary>
   Task StartScanningAsync(CancellationToken cancellationToken = default);



   /// <summary>Stops listening for BLE advertisements.</summary>
   Task StopScanningAsync(CancellationToken cancellationToken = default);



   /// <summary>Attempts OS-level Bluetooth pairing with the specified device address.</summary>
   Task<bool> PairAsync(ulong bluetoothAddress, CancellationToken cancellationToken = default);



   /// <summary>Opens a GATT connection and subscribes to Push Event and Statistics notifications.</summary>
   Task ConnectAsync(ulong bluetoothAddress, CancellationToken cancellationToken = default);



   /// <summary>Closes any active GATT connection cleanly.</summary>
   Task DisconnectAsync(CancellationToken cancellationToken = default);



   /// <summary>Enumerates and reads all discovered GATT characteristics for full state inspection.</summary>
   Task<IReadOnlyList<GattCharacteristicSnapshot>> ReadAllCharacteristicsAsync(CancellationToken cancellationToken = default);



   /// <summary>Reads a single GATT characteristic value, or returns null when absent.</summary>
   Task<byte[]?> ReadCharacteristicAsync(Guid characteristicUuid, CancellationToken cancellationToken = default);



   /// <summary>Writes raw bytes to a GATT characteristic.</summary>
   Task WriteCharacteristicAsync(Guid characteristicUuid, byte[] payload, CancellationToken cancellationToken = default);
}

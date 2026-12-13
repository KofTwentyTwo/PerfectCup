/*
 * Copyright (c) 2026 James Maes
 * SPDX-License-Identifier: MIT
 */

using System.Globalization;


namespace PerfectCup.Windows.Core.Ember;

/// <summary>Bluetooth Low Energy service UUIDs, characteristic UUIDs, and manufacturer IDs used by Ember mugs.</summary>
public static class EmberUuids
{
   /// <summary>Registered Bluetooth SIG company identifier advertised by Ember devices.</summary>
   public const ushort EmberCompanyId = 0x03C1;

   /// <summary>Alternate company identifier observed on some Ember firmware revisions.</summary>
   public const ushort TestingCompanyId = 0xFFFF;

   /// <summary>Primary GATT service UUID for Ember Mug, Mug 2, Mug 3, Cup, and Tumbler.</summary>
   public static readonly Guid StandardService = new("fc543622-236c-4c94-8fa9-944a3e5353fa");

   /// <summary>Primary GATT service UUID for Ember Travel Mug.</summary>
   public static readonly Guid TravelMugService = new("fc543621-236c-4c94-8fa9-944a3e5353fa");

   /// <summary>Secondary GATT service UUID observed on some Ember Travel Mug firmware versions.</summary>
   public static readonly Guid TravelMugServiceAlt = new("fc5421a1-236c-4c94-8fa9-944a3e5353fa");

   /// <summary>All known Ember GATT service UUIDs.</summary>
   public static IReadOnlyList<Guid> AllServices { get; } =
   [
      StandardService,
      TravelMugService,
      TravelMugServiceAlt,
   ];

   /// <summary>All known Travel Mug service UUIDs.</summary>
   public static IReadOnlyList<Guid> TravelMugServices { get; } =
   [
      TravelMugService,
      TravelMugServiceAlt,
   ];

   /// <summary>Characteristic UUID for Mug Name (0x0001).</summary>
   public static readonly Guid MugName = ForCharacteristic(EmberCharacteristicKind.MugName);

   /// <summary>Characteristic UUID for Current Temperature (0x0002).</summary>
   public static readonly Guid CurrentTemperature = ForCharacteristic(EmberCharacteristicKind.CurrentTemperature);

   /// <summary>Characteristic UUID for Target Temperature (0x0003).</summary>
   public static readonly Guid TargetTemperature = ForCharacteristic(EmberCharacteristicKind.TargetTemperature);

   /// <summary>Characteristic UUID for Temperature Unit (0x0004).</summary>
   public static readonly Guid TemperatureUnit = ForCharacteristic(EmberCharacteristicKind.TemperatureUnit);

   /// <summary>Characteristic UUID for Liquid Level (0x0005).</summary>
   public static readonly Guid LiquidLevel = ForCharacteristic(EmberCharacteristicKind.LiquidLevel);

   /// <summary>Characteristic UUID for Date, Time, and Timezone (0x0006).</summary>
   public static readonly Guid DateTimeAndZone = ForCharacteristic(EmberCharacteristicKind.DateTimeAndZone);

   /// <summary>Characteristic UUID for Battery Info (0x0007).</summary>
   public static readonly Guid Battery = ForCharacteristic(EmberCharacteristicKind.Battery);

   /// <summary>Characteristic UUID for Liquid State (0x0008).</summary>
   public static readonly Guid LiquidState = ForCharacteristic(EmberCharacteristicKind.LiquidState);

   /// <summary>Characteristic UUID for Travel Mug Volume (0x0009).</summary>
   public static readonly Guid Volume = ForCharacteristic(EmberCharacteristicKind.Volume);

   /// <summary>Characteristic UUID for Last Location (0x000A).</summary>
   public static readonly Guid LastLocation = ForCharacteristic(EmberCharacteristicKind.LastLocation);

   /// <summary>Characteristic UUID for Acceleration (0x000B).</summary>
   public static readonly Guid Acceleration = ForCharacteristic(EmberCharacteristicKind.Acceleration);

   /// <summary>Characteristic UUID for Firmware Info (0x000C).</summary>
   public static readonly Guid Firmware = ForCharacteristic(EmberCharacteristicKind.Firmware);

   /// <summary>Characteristic UUID for Mug ID and Serial Number (0x000D).</summary>
   public static readonly Guid MugId = ForCharacteristic(EmberCharacteristicKind.MugId);

   /// <summary>Characteristic UUID for DSK (0x000E).</summary>
   public static readonly Guid Dsk = ForCharacteristic(EmberCharacteristicKind.Dsk);

   /// <summary>Characteristic UUID for UDSK (0x000F).</summary>
   public static readonly Guid Udsk = ForCharacteristic(EmberCharacteristicKind.Udsk);

   /// <summary>Characteristic UUID for Control Register Address (0x0010).</summary>
   public static readonly Guid ControlRegisterAddress = ForCharacteristic(EmberCharacteristicKind.ControlRegisterAddress);

   /// <summary>Characteristic UUID for Control Register Data / Battery Voltage (0x0011).</summary>
   public static readonly Guid ControlRegisterData = ForCharacteristic(EmberCharacteristicKind.ControlRegisterData);

   /// <summary>Characteristic UUID for Push Events (0x0012).</summary>
   public static readonly Guid PushEvent = ForCharacteristic(EmberCharacteristicKind.PushEvent);

   /// <summary>Characteristic UUID for Statistics stream (0x0013).</summary>
   public static readonly Guid Statistics = ForCharacteristic(EmberCharacteristicKind.Statistics);

   /// <summary>Characteristic UUID for LED Color RGBA (0x0014).</summary>
   public static readonly Guid LedColor = ForCharacteristic(EmberCharacteristicKind.LedColor);

   private static readonly Dictionary<Guid, EmberCharacteristicKind> s_kindByUuid = BuildKindLookup();



   /// <summary>Builds the full 128-bit GATT UUID for a known Ember characteristic.</summary>
   public static Guid ForCharacteristic(EmberCharacteristicKind kind)
      => new(string.Create(CultureInfo.InvariantCulture, $"fc54{(int)kind:x4}-236c-4c94-8fa9-944a3e5353fa"));



   /// <summary>Returns whether a service UUID belongs to an Ember device.</summary>
   public static bool IsEmberService(Guid uuid)
      => uuid == StandardService || uuid == TravelMugService || uuid == TravelMugServiceAlt;



   /// <summary>Looks up the known <see cref="EmberCharacteristicKind"/> for a UUID, if recognized.</summary>
   public static EmberCharacteristicKind? TryGetCharacteristicKind(Guid uuid)
      => s_kindByUuid.TryGetValue(uuid, out EmberCharacteristicKind kind) ? kind : null;



   /// <summary>Returns a human-readable label for a characteristic UUID.</summary>
   public static string GetCharacteristicName(Guid uuid)
      => TryGetCharacteristicKind(uuid) switch
      {
         EmberCharacteristicKind.MugName => "Mug Name",
         EmberCharacteristicKind.CurrentTemperature => "Current Temperature",
         EmberCharacteristicKind.TargetTemperature => "Target Temperature",
         EmberCharacteristicKind.TemperatureUnit => "Temperature Unit",
         EmberCharacteristicKind.LiquidLevel => "Liquid Level",
         EmberCharacteristicKind.DateTimeAndZone => "Date, Time & Zone",
         EmberCharacteristicKind.Battery => "Battery",
         EmberCharacteristicKind.LiquidState => "Liquid State",
         EmberCharacteristicKind.Volume => "Volume Level",
         EmberCharacteristicKind.LastLocation => "Last Location",
         EmberCharacteristicKind.Acceleration => "Acceleration",
         EmberCharacteristicKind.Firmware => "Firmware Info",
         EmberCharacteristicKind.MugId => "Mug ID & Serial",
         EmberCharacteristicKind.Dsk => "DSK",
         EmberCharacteristicKind.Udsk => "UDSK",
         EmberCharacteristicKind.ControlRegisterAddress => "Control Register Address",
         EmberCharacteristicKind.ControlRegisterData => "Control Register Data",
         EmberCharacteristicKind.PushEvent => "Push Event",
         EmberCharacteristicKind.Statistics => "Statistics",
         EmberCharacteristicKind.LedColor => "LED Color",
         _ => uuid.ToString("D"),
      };



   /// <summary>Constructs the reverse UUID-to-kind lookup map.</summary>
   private static Dictionary<Guid, EmberCharacteristicKind> BuildKindLookup()
   {
      var map = new Dictionary<Guid, EmberCharacteristicKind>();
      foreach(EmberCharacteristicKind kind in Enum.GetValues<EmberCharacteristicKind>())
      {
         map[ForCharacteristic(kind)] = kind;
      }
      return map;
   }
}

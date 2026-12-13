/*
 * Copyright (c) 2026 James Maes
 * SPDX-License-Identifier: MIT
 */

namespace PerfectCup.Windows.Core.Ember;

/// <summary>Decoded Ember hardware model, finish colour, capacity, and capability flags.</summary>
public sealed record EmberModelInfo(EmberDeviceModel Model, EmberDeviceColour Colour)
{
   /// <summary>Default unknown model info.</summary>
   public static EmberModelInfo Unknown { get; } = new(EmberDeviceModel.Unknown, EmberDeviceColour.Unknown);



   /// <summary>Human-readable product name.</summary>
   public string DisplayName => Model switch
   {
      EmberDeviceModel.Cup6Oz => "Ember Cup (6oz)",
      EmberDeviceModel.Mug1TenOz => "Ember Mug (10oz)",
      EmberDeviceModel.Mug1FourteenOz => "Ember Mug (14oz)",
      EmberDeviceModel.Mug2TenOz => "Ember Mug 2 (10oz)",
      EmberDeviceModel.Mug2FourteenOz => "Ember Mug 2 (14oz)",
      EmberDeviceModel.Mug3TenOz => "Ember Mug 3 (10oz)",
      EmberDeviceModel.Mug3FourteenOz => "Ember Mug 3 (14oz)",
      EmberDeviceModel.TravelMug12Oz => "Ember Travel Mug (12oz)",
      EmberDeviceModel.Tumbler16Oz => "Ember Tumbler (16oz)",
      _ => "Ember Device",
   };



   /// <summary>Ember factory model code.</summary>
   public string ModelCode => Model switch
   {
      EmberDeviceModel.Cup6Oz => "CM21S",
      EmberDeviceModel.Mug1TenOz => "CM17",
      EmberDeviceModel.Mug1FourteenOz => "CM17P",
      EmberDeviceModel.Mug2TenOz => "CM19/CM21M",
      EmberDeviceModel.Mug2FourteenOz => "CM19P/CM21L",
      EmberDeviceModel.Mug3TenOz => "CM2510",
      EmberDeviceModel.Mug3FourteenOz => "CM2514",
      EmberDeviceModel.TravelMug12Oz => "TM19",
      EmberDeviceModel.Tumbler16Oz => "CM21XL",
      _ => "Unknown",
   };



   /// <summary>Nominal liquid capacity in milliliters, or null when the model is unknown.</summary>
   public int? CapacityMl => Model switch
   {
      EmberDeviceModel.Cup6Oz => 178,
      EmberDeviceModel.Mug1TenOz or EmberDeviceModel.Mug2TenOz or EmberDeviceModel.Mug3TenOz => 295,
      EmberDeviceModel.TravelMug12Oz => 355,
      EmberDeviceModel.Mug1FourteenOz or EmberDeviceModel.Mug2FourteenOz or EmberDeviceModel.Mug3FourteenOz => 414,
      EmberDeviceModel.Tumbler16Oz => 473,
      _ => null,
   };



   /// <summary>Device family used to interpret model-specific characteristics.</summary>
   public EmberDeviceType DeviceType => Model switch
   {
      EmberDeviceModel.TravelMug12Oz => EmberDeviceType.TravelMug,
      EmberDeviceModel.Tumbler16Oz => EmberDeviceType.Tumbler,
      EmberDeviceModel.Cup6Oz => EmberDeviceType.Cup,
      _ => EmberDeviceType.Mug,
   };



   /// <summary>Whether the hardware exposes the writable Mug Name characteristic.</summary>
   public bool SupportsName => DeviceType == EmberDeviceType.Mug
      && Model is not (EmberDeviceModel.Mug3TenOz or EmberDeviceModel.Mug3FourteenOz);



   /// <summary>Whether the hardware has a configurable RGB LED indicator.</summary>
   public bool SupportsLedColor => DeviceType != EmberDeviceType.TravelMug;



   /// <summary>Whether the hardware exposes a speaker volume characteristic.</summary>
   public bool SupportsVolumeLevel => DeviceType == EmberDeviceType.TravelMug;
}

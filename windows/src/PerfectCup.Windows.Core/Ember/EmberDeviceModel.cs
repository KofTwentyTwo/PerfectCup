/*
 * Copyright (c) 2026 James Maes
 * SPDX-License-Identifier: MIT
 */

namespace PerfectCup.Windows.Core.Ember;

/// <summary>Known Ember hardware models identified from BLE advertisement data.</summary>
public enum EmberDeviceModel
{
   /// <summary>Unrecognized or unadvertised model.</summary>
   Unknown,

   /// <summary>Ember Cup 6oz (CM21S).</summary>
   Cup6Oz,

   /// <summary>Ember Mug 1 10oz (CM17).</summary>
   Mug1TenOz,

   /// <summary>Ember Mug 1 14oz (CM17P).</summary>
   Mug1FourteenOz,

   /// <summary>Ember Mug 2 10oz (CM19/CM21M).</summary>
   Mug2TenOz,

   /// <summary>Ember Mug 2 14oz (CM19P/CM21L).</summary>
   Mug2FourteenOz,

   /// <summary>Ember Mug 3 10oz (CM2510).</summary>
   Mug3TenOz,

   /// <summary>Ember Mug 3 14oz (CM2514).</summary>
   Mug3FourteenOz,

   /// <summary>Ember Travel Mug 12oz (TM19).</summary>
   TravelMug12Oz,

   /// <summary>Ember Tumbler 16oz (CM21XL).</summary>
   Tumbler16Oz,
}

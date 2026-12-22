/*
 * Copyright (c) 2026 James Maes
 * SPDX-License-Identifier: MIT
 */

namespace PerfectCup.Windows.Core.Mug;

/// <summary>Root JSON document persisted to <c>battery-endurance.json</c> under the per-user data directory.</summary>
public sealed class BatteryEnduranceStoreData
{
   /// <summary>Maximum number of completed trials retained across mugs.</summary>
   public const int MaxStoredTrials = 200;

   /// <summary>Schema version for forward-compatible deserialization.</summary>
   public int SchemaVersion { get; set; } = 1;

   /// <summary>Chronological list of completed endurance trials.</summary>
   public IList<BatteryEnduranceTrial> Trials { get; set; } = [];



   /// <summary>Normalizes persisted trials and trims oldest entries beyond <see cref="MaxStoredTrials"/>.</summary>
   public void Sanitize()
   {
      SchemaVersion = 1;
      Trials ??= [];
      for(int index = Trials.Count - 1; index >= 0; index--)
      {
         BatteryEnduranceTrial? trial = Trials[index];
         if(trial is null)
         {
            Trials.RemoveAt(index);
            continue;
         }

         trial.Sanitize();
         if(string.IsNullOrWhiteSpace(trial.MugKey) || trial.DurationMinutes <= 0.0)
         {
            Trials.RemoveAt(index);
         }
      }

      while(Trials.Count > MaxStoredTrials)
      {
         Trials.RemoveAt(0);
      }
   }
}

/*
 * Copyright (c) 2026 James Maes
 * SPDX-License-Identifier: MIT
 */

using System.Text.Json.Serialization;
using PerfectCup.Windows.Core.Mug;


namespace PerfectCup.Windows.Core;

/// <summary>
/// Source-generated JSON serializer context for <see cref="AppSettings"/> and <see cref="EmberDebugSnapshot"/>,
/// avoiding reflection in trimmed and AOT-compatible builds.
/// </summary>
[JsonSourceGenerationOptions(WriteIndented = true)]
[JsonSerializable(typeof(AppSettings))]
[JsonSerializable(typeof(EmberDebugSnapshot))]
[JsonSerializable(typeof(BatteryEnduranceStoreData))]
[JsonSerializable(typeof(BatteryEnduranceSummary))]
internal sealed partial class AppSettingsContext : JsonSerializerContext
{
}

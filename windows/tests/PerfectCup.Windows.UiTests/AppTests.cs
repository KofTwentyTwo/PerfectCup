/*
 * Copyright (c) 2026 James Maes
 * SPDX-License-Identifier: MIT
 */

using FlaUI.Core.AutomationElements;


namespace PerfectCup.Windows.UiTests;

/// <summary>
/// End-to-end tests of the real PerfectCup app: the AppKit shell pieces plus live mug
/// telemetry, temperature controls, battery endurance display, and diagnostics via the simulated transport.
/// UI tests share one desktop, so they never run in parallel.
/// </summary>
[Collection("Desktop")]
public class AppTests
{
   /// <summary>Splash: shows, then dismisses itself.</summary>
   [IsolatedFact]
   public void Splash_ShowsThenDismissesItself()
   {
      using var session = new AppSession(showSplash: true);
      session.WaitForElement("AppKitSplash");
      session.WaitForElementGone("AppKitSplash", TimeSpan.FromSeconds(15));
   }



   /// <summary>About: shows the build version.</summary>
   [IsolatedFact]
   public void About_ShowsTheBuildVersion()
   {
      using var session = new AppSession();
      session.InvokeMenuItem("HelpMenu", "AboutMenuItem");
      session.WaitFor(() => session.FindInApp(cf => cf.ByName("Copy version")), "copy version command");
      AutomationElement version = session.WaitForElement("AboutVersionText");
      Assert.StartsWith("Version ", version.Name, StringComparison.Ordinal);
      session.Capture("about");
      session.ClickButton("Close");
      session.WaitForElementGone("AboutVersionText");
   }



   /// <summary>Activity log: opens a window showing the log.</summary>
   [IsolatedFact]
   public void ActivityLog_OpensAWindowShowingTheLog()
   {
      using var session = new AppSession();
      session.InvokeMenuItem("ViewMenu", "ActivityLogMenuItem");
      string title = AppIdentity.Info.DisplayName + " — Activity log";
      session.WaitFor(
         () => session.TopLevelWindows().FirstOrDefault(window => string.Equals(window.Name, title, StringComparison.Ordinal)),
         "the activity log window");
   }



   /// <summary>Theme: the choice is saved to settings.json.</summary>
   [IsolatedFact]
   public void ThemeChoice_IsSaved()
   {
      using var session = new AppSession();
      session.InvokeMenuItem("FileMenu", "SettingsMenuItem");
      session.Expand("ThemeBox");
      session.ClickElement("ThemeDark");
      session.WaitFor(
         () => session.ReadSettings().Contains("\"Theme\": \"Dark\"", StringComparison.Ordinal) ? session.MainWindow : null,
         "settings.json to record the dark theme");
   }



   /// <summary>Updates: a build that was not installed by Velopack says updates need an install.</summary>
   [IsolatedFact]
   public void CheckForUpdates_InALooseBuild_SaysUpdatesNeedAnInstall()
   {
      using var session = new AppSession();
      session.InvokeMenuItem("HelpMenu", "CheckForUpdatesMenuItem");
      session.WaitFor(
         () => session.FindInApp(cf => cf.ByName("Updates are only available in installed builds.")),
         "the not-installed message");
      session.ClickButton("OK");
   }



   /// <summary>Verify that the hex field and readback agree after a preset and a custom color.</summary>
   [IsolatedFact]
   public void Led_MatchesConfirmedColor()
   {
      using var session = new AppSession();
      session.ClickElement("DemoMugButton");
      session.WaitFor(() => session.FindInApp(cf => cf.ByAutomationId("CurrentTempHeroText")) is { } text
         && text.Name.Contains("°F", StringComparison.Ordinal) ? text : null, "demo connection");
      session.WaitForElement("PersonalizationSection").Patterns.ExpandCollapse.Pattern.Expand();
      session.ClickElement("BlueLedButton");
      session.WaitFor(() => session.WaitForElement("LedHexBox") is { } box && string.Equals(box.Patterns.Value.Pattern.Value.Value, "#2563EB", StringComparison.Ordinal) ? box : null, "blue hex");
      session.EnterText("LedHexBox", "#172839");
      session.ClickElement("ApplyLedButton");
      session.WaitFor(() => session.FindInApp(cf => cf.ByName("Mug confirmed LED color #172839.")), "mug readback");
   }



   /// <summary>Connection options are independent and the startup registration is disabled in tests.</summary>
   [IsolatedFact]
   public void Connections_SavesPairedAndMultipleMugs()
   {
      using var session = new AppSession();
      session.ClickElement("NavSettingsItem");
      Assert.False(session.WaitForElement("StartWithWindowsToggle").IsEnabled);
      session.ClickElement("AutoReconnectToggle");
      session.ClickElement("MultipleMugsToggle");
      session.WaitFor(() => session.ReadSettings().Contains("\"ConnectMultipleMugs\": true", StringComparison.Ordinal)
         ? session.MainWindow : null, "multiple mug preference");
      Assert.Contains("\"AutoReconnect\": true", session.ReadSettings(), StringComparison.Ordinal);
   }



   /// <summary>Master notification preference is saved separately from the individual alerts.</summary>
   [IsolatedFact]
   public void Notifications_CanBeMuted()
   {
      using var session = new AppSession();
      session.ClickElement("NavSettingsItem");
      session.WaitForElement("BatteryMenu");
      session.Capture("settings");
      session.Expand("BatteryMenu");
      session.WaitFor(() => session.FindInApp(cf => cf.ByName("5%").And(cf.ByControlType(FlaUI.Core.Definitions.ControlType.ListItem))), "5% option")
         .Patterns.SelectionItem.Pattern.Select();
      session.WaitFor(() => session.ReadSettings().Contains("\"LowBatteryAlertThreshold\": 5", StringComparison.Ordinal) ? session.MainWindow : null, "5% warning");
      session.ClickElement("NotificationsToggle");
      session.WaitFor(() => session.ReadSettings().Contains("\"NotificationsEnabled\": false", StringComparison.Ordinal) ? session.MainWindow : null, "notification switch");
      Assert.False(session.WaitForElement("BatteryMenu").IsEnabled);
      session.ClickElement("NotificationsToggle");
      session.WaitFor(() => session.WaitForElement("BatteryMenu").IsEnabled ? session.MainWindow : null, "alerts re-enabled");
      Assert.Contains("\"LowBatteryAlertThreshold\": 5", session.ReadSettings(), StringComparison.Ordinal);
   }



   /// <summary>Use the actual popup to change precise targets, units, presets and heating.</summary>
   [IsolatedFact]
   public void QuickControls_ConnectedMug()
   {
      using var session = new AppSession(lightTheme: true);
      session.ClickElement("DemoMugButton");
      session.WaitFor(() => session.FindInApp(cf => cf.ByName("135.5°F")), "connected mug");
      session.InvokeMenuItem("ViewMenu", "QuickControlsMenuItem");
      AutomationElement window = session.WaitFor(() => session.TopLevelWindows().FirstOrDefault(item =>
         string.Equals(item.Name, "PerfectCup Quick Controls", StringComparison.Ordinal)), "tray popup");
      AutomationElement target = session.WaitForElement("QuickTarget");
      Assert.Equal("135.5°F", target.Name);
      Assert.Equal("On Coaster", session.WaitForElement("QuickCoaster").Name);
      session.Capture("tray", window);
      Assert.True(session.WaitForElement("QuickSettings").BoundingRectangle.Bottom <= window.BoundingRectangle.Bottom);
      session.ClickElement("QuickIncrease");
      session.ClickElement("QuickIncrease");
      session.ClickElement("QuickIncrease");
      session.WaitFor(() => string.Equals(target.Name, "138.5°F", StringComparison.Ordinal) ? target : null, "rapid multi-step up");
      Assert.True(session.WaitForElement("QuickIncrease").IsEnabled);
      Assert.False(window.IsOffscreen);
      session.ClickElement("QuickDecrease");
      session.WaitFor(() => string.Equals(target.Name, "137.5°F", StringComparison.Ordinal) ? target : null, "fractional step down");
      session.ClickElement("QuickPreset2");
      session.WaitFor(() => string.Equals(target.Name, "140.0°F", StringComparison.Ordinal) ? target : null, "tea preset");
      session.Capture("tray-preset", window);
      session.ClickElement("QuickCelsius");
      session.WaitFor(() => string.Equals(target.Name, "60.0°C", StringComparison.Ordinal) ? target : null, "Celsius");
      session.ClickElement("QuickHeater");
      session.WaitFor(() => string.Equals(target.Name, "Off", StringComparison.Ordinal) ? target : null, "heater off");
      Assert.False(session.WaitForElement("QuickIncrease").IsEnabled);
      session.Capture("tray-off", window);
      session.ClickElement("QuickHeater");
      session.WaitFor(() => string.Equals(target.Name, "60.0°C", StringComparison.Ordinal) ? target : null, "last target restored");
      session.ClickElement("QuickDeviceSwitchButton");
      AutomationElement activeDevice = session.WaitForElement("QuickDevice0");
      Assert.Contains("Desk Mug", activeDevice.Name, StringComparison.Ordinal);
      session.Capture("tray-switcher", window);
      session.ClickElement("QuickDevice0");
      session.WaitForElementGone("QuickDevice0");
      session.ClickElement("QuickSettings");
      session.WaitForElement("BatteryMenu");
      session.WaitForElementGone("QuickTarget");
   }



   /// <summary>Disconnected users see a short path to pairing without stale controls.</summary>
   [IsolatedFact]
   public void QuickControls_DisconnectedMug()
   {
      using var session = new AppSession();
      session.InvokeMenuItem("ViewMenu", "QuickControlsMenuItem");
      session.WaitForElement("QuickDevices");
      AutomationElement window = session.WaitFor(() => session.TopLevelWindows().FirstOrDefault(item =>
         string.Equals(item.Name, "PerfectCup Quick Controls", StringComparison.Ordinal)), "offline popup");
      session.Capture("tray-disconnected", window);
      Assert.Null(session.FindInApp(cf => cf.ByAutomationId("QuickIncrease")));
      session.ClickElement("QuickDevices");
      session.WaitForElement("ScanButton");
   }



   /// <summary>Simulated polling preserves an uncommitted fractional target until Apply.</summary>
   [IsolatedFact]
   public void Temperature_DraftSurvivesRefresh()
   {
      using var session = new AppSession();
      session.ClickElement("DemoMugButton");
      session.WaitFor(() => session.FindInApp(cf => cf.ByName("135.5°F")), "simulated target");
      AutomationElement editor = session.WaitForElement("TargetTempNumberBox");
      Assert.Equal(135.5, editor.Patterns.RangeValue.Pattern.Value.Value);
      Assert.False(session.WaitForElement("ApplyTargetButton").IsEnabled);
      editor.Patterns.RangeValue.Pattern.SetValue(144.5);
      session.ClickElement("UnitCelsiusButton");
      session.WaitFor(() => editor.Patterns.RangeValue.Pattern.Value.Value == 62.5 ? editor : null, "draft in Celsius");
      session.ClickElement("UnitFahrenheitButton");
      session.WaitFor(() => editor.Patterns.RangeValue.Pattern.Value.Value == 144.5 ? editor : null, "draft in Fahrenheit");
      session.Capture("draft");
      int previousRefresh = session.ReadLogs().LastIndexOf("Refreshed ", StringComparison.Ordinal);
      session.InvokeMenuItem("MugMenu", "RefreshMenuItem");
      session.WaitFor(() => session.ReadLogs().LastIndexOf("Refreshed ", StringComparison.Ordinal) > previousRefresh
         ? session.MainWindow : null, "new GATT refresh recorded");
      Assert.Equal(144.5, editor.Patterns.RangeValue.Pattern.Value.Value);
      session.ClickElement("ApplyTargetButton");
      session.WaitFor(() => session.FindInApp(cf => cf.ByName("144.5°F")), "new target");
      session.Capture("home");
      session.MainWindow.Patterns.Transform.Pattern.Resize(920, 720);
      session.WaitFor(() => session.WaitForElement("BatteryChargeText").BoundingRectangle.Top
         > editor.BoundingRectangle.Bottom ? editor : null, "stacked telemetry");
      session.Capture("compact");
      Assert.False(session.WaitForElement("ApplyTargetButton").IsEnabled);
   }



   /// <summary>Simulated mug flow: connects, shows live temp and honest battery health, turns heater off, and inspects Diagnostics.</summary>
   [IsolatedFact]
   public void DemoMug_ShowsLiveTelemetryControlsAndDiagnostics()
   {
      using var session = new AppSession();

      session.ClickElement("DemoMugButton");
      session.WaitFor(
         () => session.FindInApp(cf => cf.ByAutomationId("CurrentTempHeroText")) is { } text
            && text.Name.Contains("°F", StringComparison.Ordinal)
            ? text
            : null,
         "connected mug temperature readout");

      session.Expand("BatteryDetails");
      AutomationElement health = session.WaitForElement("BatteryHealthText");
      Assert.Contains("Not reported by mug", health.Name, StringComparison.Ordinal);

      session.ClickElement("HeaterOffButton");
      session.WaitFor(
         () => session.FindInApp(cf => cf.ByAutomationId("TargetTempHeroText")) is { } text
            && string.Equals(text.Name, "Heater Off", StringComparison.Ordinal)
            ? text
            : null,
         "heater off target readout");

      session.ClickElement("NavDiagnosticsItem");
      session.WaitForElement("StateCopyJsonButton");
      session.WaitForElement("ClearEventsButton");
      session.ClickElement("RawReadButton");
      session.WaitFor(
         () => session.FindInApp(cf => cf.ByAutomationId("RawHexBox")) is { } box && !string.IsNullOrWhiteSpace(box.Patterns.Value.PatternOrDefault?.Value.ValueOrDefault) ? box : null,
         "raw GATT hex value populated after read");
   }
}



/// <summary>UI tests share one desktop, so the collection never runs in parallel.</summary>
[CollectionDefinition("Desktop", DisableParallelization = true)]
public class DesktopCollectionDefinition
{
}



/// <summary>Skip normal test discovery runs that have no private desktop.</summary>
internal sealed class IsolatedFactAttribute : FactAttribute
{
   public IsolatedFactAttribute()
   {
      if(TestDesktop.Requested is null)
      {
         Skip = "Use build/Invoke-IsolatedUiTests.ps1 to run on a private desktop.";
      }
   }
}

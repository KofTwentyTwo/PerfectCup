/*
 * Copyright (c) 2026 James Maes
 * SPDX-License-Identifier: MIT
 */

using KofTwentyTwo.AppKit.Settings;
using KofTwentyTwo.AppKit.WinUI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.System;


namespace PerfectCup.Windows;

/// <summary>Edits app preferences without writing to the mug.</summary>
public sealed partial class MainWindow
{
   private bool _preferencesReady;



   /// <summary>Load preferences before accepting any change events, especially startup registration.</summary>
   private void InitializePreferences()
   {
      SplashToggle.IsOn = _settings.ShowSplashScreen;
      UpdateCheckToggle.IsOn = _settings.CheckForUpdatesOnStartup;
      CloseToTrayToggle.IsOn = _settings.CloseToTray;
      StartWithWindowsToggle.IsOn = _settings.StartWithWindows;
      StartWithWindowsToggle.IsEnabled = TestDesktop.Requested is null;
      AutoReconnectToggle.IsOn = _settings.AutoReconnect;
      MultipleMugsToggle.IsOn = _settings.ConnectMultipleMugs;
      NotificationsToggle.IsOn = _settings.NotificationsEnabled;
      BatteryMenu.IsEnabled = NotifyTargetToggle.IsEnabled = _settings.NotificationsEnabled;
      NotifyTargetToggle.IsOn = _settings.NotifyOnTargetReached;
      ThemeBox.SelectedItem = _settings.ThemeKind switch { AppTheme.Light => ThemeLight, AppTheme.Dark => ThemeDark, _ => ThemeSystem };
      foreach(int threshold in AppSettings.AllowedLowBatteryThresholds)
      {
         var item = new ComboBoxItem { Tag = threshold, Content = threshold == 0 ? "Off" : $"{threshold}%" };
         BatteryMenu.Items.Add(item);
         if(threshold == _settings.LowBatteryAlertThreshold)
         {
            BatteryMenu.SelectedItem = item;
         }
      }

      const VirtualKey Comma = (VirtualKey)0xBC;
      var settings = new KeyboardAccelerator { Key = Comma, Modifiers = VirtualKeyModifiers.Control };
      settings.Invoked += (_, args) =>
      {
         MainNavView.SelectedItem = NavSettingsItem;
         args.Handled = true;
      };
      RootGrid.KeyboardAccelerators.Add(settings);

      var refresh = new KeyboardAccelerator { Key = VirtualKey.F5 };
      refresh.Invoked += async (_, args) =>
      {
         args.Handled = true;
         if(_controller.IsConnected)
         {
            await _controller.RefreshAllCharacteristicsAsync();
         }
      };
      RootGrid.KeyboardAccelerators.Add(refresh);
      _preferencesReady = true;
   }



   /// <summary>Persist switches and apply changes to the connection policy immediately.</summary>
   private async void Preference_Toggled(object sender, RoutedEventArgs e)
   {
      if(!_preferencesReady)
      {
         return;
      }

      if(ReferenceEquals(sender, StartWithWindowsToggle) && !StartupRegistration.Apply(StartWithWindowsToggle.IsOn))
      {
         _preferencesReady = false;
         StartWithWindowsToggle.IsOn = _settings.StartWithWindows;
         _preferencesReady = true;
         SettingsFeedback.Text = "Could not update the Start with Windows registry entry.";
         return;
      }

      _settings.StartWithWindows = StartWithWindowsToggle.IsOn;
      _settings.CheckForUpdatesOnStartup = UpdateCheckToggle.IsOn;
      _settings.ShowSplashScreen = SplashToggle.IsOn;
      _settings.CloseToTray = CloseToTrayToggle.IsOn;
      _settings.AutoReconnect = AutoReconnectToggle.IsOn;
      _settings.ConnectMultipleMugs = MultipleMugsToggle.IsOn;
      _settings.NotificationsEnabled = NotificationsToggle.IsOn;
      _settings.NotifyOnTargetReached = NotifyTargetToggle.IsOn;
      BatteryMenu.IsEnabled = NotifyTargetToggle.IsEnabled = _settings.NotificationsEnabled;
      SaveSettings();

      if(ReferenceEquals(sender, AutoReconnectToggle) || ReferenceEquals(sender, MultipleMugsToggle))
      {
         await _connections.PollAsync();
      }
   }



   /// <summary>Save the app theme or the shared battery warning level.</summary>
   private void Preference_SelectionChanged(object sender, SelectionChangedEventArgs e)
   {
      if(!_preferencesReady)
      {
         return;
      }

      if(ReferenceEquals(sender, ThemeBox))
      {
         _settings.Theme = (ReferenceEquals(ThemeBox.SelectedItem, ThemeDark) ? AppTheme.Dark
            : ReferenceEquals(ThemeBox.SelectedItem, ThemeLight) ? AppTheme.Light : AppTheme.System).ToString();
         WinUIShell.ApplyTheme(RootGrid, _settings.ThemeKind);
         _trayFlyout?.ApplyTheme(_settings.ThemeKind);
      }
      else if(BatteryMenu.SelectedItem is ComboBoxItem { Tag: int threshold })
      {
         _settings.LowBatteryAlertThreshold = threshold;
      }
      SaveSettings();
   }
}

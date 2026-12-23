/*
 * Copyright (c) 2026 James Maes
 * SPDX-License-Identifier: MIT
 */

using System.ComponentModel;
using System.Globalization;
using System.Runtime.InteropServices;
using KofTwentyTwo.AppKit.WinUI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.Graphics;
using Windows.System;
using WinRT.Interop;


namespace PerfectCup.Windows.Tray;

/// <summary>Quick adjustments for the active mug, scoped to the lifetime of that session.</summary>
public sealed partial class TrayFlyoutWindow : Window
{
   private const int LogicalWidth = 352;
   private readonly EmberMugController _controller;
   private readonly TargetAdjustmentCoordinator _coordinator;
   private readonly Action _openHome;
   private readonly Action _openSettings;
   private readonly Action _openDevices;
   private readonly List<(TemperaturePreset Preset, Button Button, TextBlock Temperature)> _presets = [];
   private bool _closing;
   private bool _refreshing;
   private bool _syncingSession;
   private bool _committingUnit;
   private EmberTemperatureUnit? _pendingUnit;
   private string? _unitError;
   private int _pendingRefresh;
   private PointInt32 _anchor;
   private RectInt32 _workArea;



   /// <summary>Constructs the panel once so telemetry never replaces focused controls.</summary>
   public TrayFlyoutWindow(EmberMugController controller, Action openHome, Action openSettings, Action openDevices)
   {
      _controller = controller ?? throw new ArgumentNullException(nameof(controller));
      _openHome = openHome ?? throw new ArgumentNullException(nameof(openHome));
      _openSettings = openSettings ?? throw new ArgumentNullException(nameof(openSettings));
      _openDevices = openDevices ?? throw new ArgumentNullException(nameof(openDevices));
      InitializeComponent();

      _coordinator = _controller.CreateTargetCoordinator();
      _coordinator.StateChanged += (_, _) =>
      {
         if(!_syncingSession)
         {
            ScheduleRefresh();
         }
      };

      if(AppWindow.Presenter is OverlappedPresenter presenter)
      {
         presenter.IsAlwaysOnTop = true;
         presenter.IsResizable = false;
         presenter.IsMaximizable = false;
         presenter.IsMinimizable = false;
         presenter.SetBorderAndTitleBar(hasBorder: true, hasTitleBar: false);
      }

      try
      {
         AppWindow.IsShownInSwitchers = false;
      }
      catch(NotImplementedException)
      {
         // Older Windows versions may not support hiding a window from switchers.
      }

      BuildPresetGrid();
      Activated += (_, args) =>
      {
         // UI Automation on a private desktop deactivates the popup before delivering Invoke.
         // Only the interactive desktop has real outside clicks. Escape and navigation work on both.
         if(args.WindowActivationState == WindowActivationState.Deactivated && !_closing && TestDesktop.Requested is null)
         {
            _ = _coordinator.FlushAsync();
            AppWindow.Hide();
         }
      };
      AppWindow.Closing += (sender, args) =>
      {
         if(!_closing)
         {
            args.Cancel = true;
            _ = _coordinator.FlushAsync();
            AppWindow.Hide();
         }
      };
      _controller.PropertyChanged += OnControllerPropertyChanged;
   }



   /// <summary>Follow the app theme, including changes while hidden.</summary>
   public void ApplyTheme(KofTwentyTwo.AppKit.Settings.AppTheme theme) => WinUIShell.ApplyTheme(FlyoutRoot, theme);



   /// <summary>Anchor to the invoking monitor. Recalculate DPI after moving between screens.</summary>
   public void ToggleNearCursor()
   {
      if(AppWindow.IsVisible)
      {
         _ = _coordinator.FlushAsync();
         AppWindow.Hide();
         return;
      }

      if(TestDesktop.Requested is not null || !GetCursorPos(out _anchor))
      {
         RectInt32 primary = DisplayArea.Primary.WorkArea;
         _anchor = new PointInt32(primary.X + primary.Width, primary.Y + primary.Height);
      }
      _workArea = DisplayArea.GetFromPoint(_anchor, DisplayAreaFallback.Nearest).WorkArea;
      _unitError = null;
      QuickError.Visibility = Visibility.Collapsed;
      RefreshView();
      double previousScale = this.DpiScale();
      PositionPanel();
      if(Math.Abs(previousScale - this.DpiScale()) > 0.001)
      {
         PositionPanel();
      }
      AppWindow.Show();
      Activate();
      if(TestDesktop.Requested is null)
      {
         _ = SetForegroundWindow(WindowNative.GetWindowHandle(this));
      }
   }



   /// <summary>Size to the actual content with a scrollable fallback for short work areas.</summary>
   private void PositionPanel()
   {
      double scale = this.DpiScale();
      int margin = (int)Math.Round(10 * scale);
      int maxWidth = Math.Max(1, _workArea.Width - (2 * margin));
      int maxHeight = Math.Max(1, _workArea.Height - (2 * margin));
      int width = Math.Min((int)Math.Ceiling(LogicalWidth * scale), maxWidth);
      PanelContent.Measure(new global::Windows.Foundation.Size(width / scale, double.PositiveInfinity));
      int height = Math.Clamp((int)Math.Ceiling(PanelContent.DesiredSize.Height * scale), 1, maxHeight);
      if(AppWindow.ClientSize.Width != width || AppWindow.ClientSize.Height != height)
      {
         SizeInt32 outer = AppWindow.Size;
         SizeInt32 inner = AppWindow.ClientSize;
         AppWindow.Resize(new SizeInt32(width + outer.Width - inner.Width, height + outer.Height - inner.Height));
      }

      SizeInt32 size = AppWindow.Size;
      int left = _workArea.X + margin;
      int top = _workArea.Y + margin;
      int x = Math.Clamp(_anchor.X - (size.Width / 2), left, left + Math.Max(0, maxWidth - size.Width));
      int y = Math.Clamp(_anchor.Y - size.Height - margin, top, top + Math.Max(0, maxHeight - size.Height));
      AppWindow.Move(new PointInt32(x, y));
   }



   /// <summary>Reflow for content changes such as a reconnect while the panel is visible.</summary>
   private void Content_SizeChanged(object sender, SizeChangedEventArgs e)
   {
      if(AppWindow.IsVisible && !_closing)
      {
         DispatcherQueue.TryEnqueue(() =>
         {
            if(!_closing && AppWindow.IsVisible)
            {
               PositionPanel();
            }
         });
      }
   }



   /// <summary>Release the session when another mug is activated or the app exits.</summary>
   public void ForceClose()
   {
      _closing = true;
      _coordinator.Dispose();
      _controller.PropertyChanged -= OnControllerPropertyChanged;
      Close();
   }



   /// <summary>Lay out saved presets in equal columns, wrapping additional rows.</summary>
   private void BuildPresetGrid()
   {
      int columns = Math.Min(3, _controller.Presets.Count);
      for(int i = 0; i < columns; i++)
      {
         QuickPresets.ColumnDefinitions.Add(new ColumnDefinition());
      }

      foreach(TemperaturePreset preset in _controller.Presets)
      {
         int index = _presets.Count;
         if(index % columns == 0)
         {
            QuickPresets.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
         }
         var temperature = new TextBlock { HorizontalAlignment = HorizontalAlignment.Center, FontSize = 12 };
         var label = new TextBlock
         {
            Text = preset.Name,
            TextTrimming = TextTrimming.CharacterEllipsis,
            TextAlignment = TextAlignment.Center,
            Style = (Style)Application.Current.Resources["BodyStrongTextBlockStyle"],
         };
         var button = new Button
         {
            HorizontalAlignment = HorizontalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Padding = new Thickness(6, 7, 6, 7),
            Content = new StackPanel { Spacing = 2, Children = { label, temperature } },
         };
         Grid.SetColumn(button, index % columns);
         Grid.SetRow(button, index / columns);
         AutomationProperties.SetAutomationId(button, string.Create(CultureInfo.InvariantCulture, $"QuickPreset{index}"));
         TemperaturePreset captured = preset;
         button.Click += (_, _) => ApplyPreset(captured);
         QuickPresets.Children.Add(button);
         _presets.Add((preset, button, temperature));
      }
   }



   /// <summary>Only touch visible controls and dispatch background BLE events to WinUI.</summary>
   private void OnControllerPropertyChanged(object? sender, PropertyChangedEventArgs e) => ScheduleRefresh();



   /// <summary>Coalesces controller and coordinator updates onto one WinUI dispatcher frame.</summary>
   private void ScheduleRefresh()
   {
      if(Interlocked.Exchange(ref _pendingRefresh, 1) != 0)
      {
         return;
      }

      DispatcherQueue.TryEnqueue(() =>
      {
         Interlocked.Exchange(ref _pendingRefresh, 0);
         if(!_closing)
         {
            SyncSessionState();
            if(AppWindow.IsVisible)
            {
               RefreshView();
            }
         }
      });
   }



   /// <summary>Keeps coordinator and pending unit bound to the active connection session.</summary>
   private void SyncSessionState()
   {
      bool connected = _controller.IsConnected;
      ulong address = connected ? _controller.ConnectedAddress : 0;
      long generation = _controller.ConnectionGeneration;
      if(_coordinator.SessionAddress != address || _coordinator.SessionGeneration != generation)
      {
         _pendingUnit = null;
         _unitError = null;
      }

      _syncingSession = true;
      try
      {
         _coordinator.SyncConfirmedTarget(address, generation, connected ? _controller.TargetTempCelsius : null);
      }
      finally
      {
         _syncingSession = false;
      }
   }



   /// <summary>Keep connection, coaster, heating and target states distinct without dimming controls.</summary>
   private void RefreshView()
   {
      SyncSessionState();
      bool connected = _controller.IsConnected;
      ConnectedControls.Visibility = Units.Visibility = ConnectedDot.Visibility = connected ? Visibility.Visible : Visibility.Collapsed;
      OfflineControls.Visibility = connected ? Visibility.Collapsed : Visibility.Visible;
      QuickMugName.Text = connected ? _controller.ConsistentMugName : AppIdentity.Info.DisplayName;
      QuickConnection.Text = connected ? (_controller.IsSimulated ? "Demo mug" : "Connected") : _controller.ConnectionState.ToString();
      PowerDetails.Visibility = connected && _controller.Battery is not null ? Visibility.Visible : Visibility.Collapsed;
      if(!connected)
      {
         QuickHint.Text = "Open Devices to choose a paired mug or pair a new one.";
         QuickError.Visibility = Visibility.Collapsed;
         return;
      }

      EmberTemperatureUnit effectiveUnit = _pendingUnit ?? _controller.TemperatureUnit;
      double? effectiveTarget = _coordinator.EffectiveTargetCelsius;
      string effectiveTargetDisplay = effectiveTarget is <= 0
         ? "Off"
         : effectiveTarget is { } targetVal
            ? EmberProtocolCodec.FormatTemperature(targetVal, effectiveUnit)
            : _controller.TargetTempDisplay;

      QuickCharge.Text = _controller.BatteryChargeDisplay;
      QuickCoaster.Text = _controller.BatteryCoasterDisplay;
      ChargeFill.Width = 15 * Math.Clamp((_controller.Battery?.Percent ?? 0) / 100.0, 0, 1);
      QuickTemperature.Text = _controller.TrayStatus.IsEmpty ? "—" : _controller.CurrentTempDisplay;
      QuickState.Text = effectiveTarget is <= 0 && !_controller.TrayStatus.IsEmpty
         ? "Heater off" : _controller.LiquidStateDisplay;
      QuickTarget.Text = effectiveTargetDisplay;
      QuickDecrease.IsEnabled = effectiveTarget > TemperaturePreset.MinCelsius;
      QuickIncrease.IsEnabled = effectiveTarget is > 0 and < TemperaturePreset.MaxCelsius;
      _refreshing = true;
      QuickHeater.IsOn = effectiveTarget is > 0;
      _refreshing = false;
      QuickHeater.IsEnabled = _controller.TargetTempCelsius is not null || _coordinator.HasPendingChange;
      QuickFahrenheit.IsChecked = effectiveUnit == EmberTemperatureUnit.Fahrenheit;
      QuickCelsius.IsChecked = effectiveUnit == EmberTemperatureUnit.Celsius;
      QuickCelsius.IsEnabled = QuickFahrenheit.IsEnabled = true;
      PresetHeading.Text = effectiveTarget is <= 0 ? "Resume heating with a preset" : "Presets";

      string? errorText = _coordinator.LastError ?? _unitError;
      QuickError.Text = errorText ?? "";
      QuickError.Visibility = string.IsNullOrEmpty(errorText) ? Visibility.Collapsed : Visibility.Visible;
      RefreshPresetButtons(effectiveUnit, effectiveTargetDisplay);
   }



   /// <summary>Updates preset button labels, tooltips, and accent state for the effective unit and target.</summary>
   private void RefreshPresetButtons(EmberTemperatureUnit effectiveUnit, string effectiveTargetDisplay)
   {
      foreach((TemperaturePreset preset, Button button, TextBlock temperature) in _presets)
      {
         button.IsEnabled = true;
         string value = EmberProtocolCodec.FormatTemperature(preset.TemperatureCelsius, effectiveUnit);
         bool active = string.Equals(value, effectiveTargetDisplay, StringComparison.Ordinal);
         if(active != (button.Style is not null))
         {
            button.Style = active ? (Style)Application.Current.Resources["AccentButtonStyle"] : null;
         }
         if(!string.Equals(temperature.Text, value, StringComparison.Ordinal))
         {
            temperature.Text = value;
            AutomationProperties.SetName(button, $"{preset.Name} {value}");
            ToolTipService.SetToolTip(button, $"{preset.Name} · {value}");
         }
      }
   }



   /// <summary>Requests a preset target through the session coordinator without dropping rapid clicks.</summary>
   private void ApplyPreset(TemperaturePreset preset)
   {
      if(!_controller.IsConnected || _closing)
      {
         return;
      }

      _unitError = null;
      _ = _coordinator.RequestTargetAsync(preset.TemperatureCelsius);
   }



   /// <summary>Send a heater toggle through the coordinator so Heater Off always preempts pending heating.</summary>
   private void Heater_Toggled(object sender, RoutedEventArgs e)
   {
      if(_refreshing || !_controller.IsConnected || _closing)
      {
         return;
      }

      bool currentlyOn = _coordinator.EffectiveTargetCelsius is > 0;
      if(QuickHeater.IsOn != currentlyOn)
      {
         _unitError = null;
         double desired = QuickHeater.IsOn ? _controller.LastActiveTargetCelsius : 0;
         _ = _coordinator.RequestTargetAsync(desired);
      }
   }



   /// <summary>Step down in the active display unit without pausing or darkening the flyout.</summary>
   private void Decrease_Click(object sender, RoutedEventArgs e)
   {
      _unitError = null;
      _ = _coordinator.Step(-1, _pendingUnit ?? _controller.TemperatureUnit);
   }



   /// <summary>Step up in the active display unit without pausing or darkening the flyout.</summary>
   private void Increase_Click(object sender, RoutedEventArgs e)
   {
      _unitError = null;
      _ = _coordinator.Step(1, _pendingUnit ?? _controller.TemperatureUnit);
   }



   /// <summary>Queues latest-wins unit switches without dropping rapid clicks or canceling pending targets.</summary>
   private void Unit_Click(object sender, RoutedEventArgs e)
   {
      if(!_controller.IsConnected || _closing)
      {
         return;
      }

      EmberTemperatureUnit unit = ReferenceEquals(sender, QuickCelsius) ? EmberTemperatureUnit.Celsius : EmberTemperatureUnit.Fahrenheit;
      EmberTemperatureUnit effective = _pendingUnit ?? _controller.TemperatureUnit;
      if(unit == effective)
      {
         RefreshView();
         return;
      }

      _pendingUnit = unit;
      _unitError = null;
      RefreshView();
      _ = CommitPendingUnitAsync();
   }



   /// <summary>Drains latest-wins display unit changes without blocking or dimming the flyout.</summary>
   private async Task CommitPendingUnitAsync()
   {
      if(_committingUnit || !_controller.IsConnected || _closing)
      {
         return;
      }

      _committingUnit = true;
      long generation = _controller.ConnectionGeneration;
      try
      {
         while(_pendingUnit is { } desired && _controller.IsConnected && !_closing && _controller.ConnectionGeneration == generation)
         {
            MugCommandResult result = await _controller.SetTemperatureUnitWithResultAsync(desired);
            if(_closing || _controller.ConnectionGeneration != generation)
            {
               return;
            }

            if(!result.Succeeded)
            {
               _unitError = "The mug didn’t accept that unit change. Try again.";
               if(_pendingUnit == desired)
               {
                  _pendingUnit = null;
               }
               return;
            }

            if(_pendingUnit == desired)
            {
               _pendingUnit = null;
               return;
            }
         }
      }
      finally
      {
         _committingUnit = false;
         if(!_closing)
         {
            RefreshView();
         }
      }
   }



   /// <summary>Escape dismisses the panel after flushing any pending target adjustment.</summary>
   private void Flyout_KeyDown(object sender, KeyRoutedEventArgs e)
   {
      if(e.Key == VirtualKey.Escape)
      {
         e.Handled = true;
         _ = _coordinator.FlushAsync();
         AppWindow.Hide();
      }
   }



   /// <summary>Open the main dashboard.</summary>
   private void Open_Click(object sender, RoutedEventArgs e) => Navigate(_openHome);



   /// <summary>Open connection management.</summary>
   private void Devices_Click(object sender, RoutedEventArgs e) => Navigate(_openDevices);



   /// <summary>Open user preferences.</summary>
   private void Settings_Click(object sender, RoutedEventArgs e) => Navigate(_openSettings);



   /// <summary>Close the popup before activating the destination window.</summary>
   private void Navigate(Action show)
   {
      _ = _coordinator.FlushAsync();
      AppWindow.Hide();
      show();
   }



   [DllImport("user32.dll")]
   [return: MarshalAs(UnmanagedType.Bool)]
   private static extern bool GetCursorPos(out PointInt32 position);



   [DllImport("user32.dll")]
   [return: MarshalAs(UnmanagedType.Bool)]
   private static extern bool SetForegroundWindow(nint window);
}

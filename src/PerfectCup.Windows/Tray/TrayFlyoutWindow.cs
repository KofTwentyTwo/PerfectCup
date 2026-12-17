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
   private readonly Action _openHome;
   private readonly Action _openSettings;
   private readonly Action _openDevices;
   private readonly List<(TemperaturePreset Preset, Button Button, TextBlock Temperature)> _presets = [];
   private bool _closing;
   private bool _writing;
   private bool _refreshing;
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
            AppWindow.Hide();
         }
      };
      AppWindow.Closing += (_, args) =>
      {
         if(!_closing)
         {
            args.Cancel = true;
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
         AppWindow.Hide();
         return;
      }

      if(TestDesktop.Requested is not null || !GetCursorPos(out _anchor))
      {
         RectInt32 primary = DisplayArea.Primary.WorkArea;
         _anchor = new PointInt32(primary.X + primary.Width, primary.Y + primary.Height);
      }
      _workArea = DisplayArea.GetFromPoint(_anchor, DisplayAreaFallback.Nearest).WorkArea;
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
         button.Click += async (_, _) => await WriteAsync(() => _controller.ApplyPresetAsync(preset));
         QuickPresets.Children.Add(button);
         _presets.Add((preset, button, temperature));
      }
   }



   /// <summary>Only touch visible controls and dispatch background BLE events to WinUI.</summary>
   private void OnControllerPropertyChanged(object? sender, PropertyChangedEventArgs e)
   {
      if(Interlocked.Exchange(ref _pendingRefresh, 1) != 0)
      {
         return;
      }
      DispatcherQueue.TryEnqueue(() =>
      {
         Interlocked.Exchange(ref _pendingRefresh, 0);
         if(!_closing && AppWindow.IsVisible)
         {
            RefreshView();
         }
      });
   }



   /// <summary>Keep connection, coaster, heating and target states distinct.</summary>
   private void RefreshView()
   {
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

      QuickCharge.Text = _controller.BatteryChargeDisplay;
      QuickCoaster.Text = _controller.BatteryCoasterDisplay;
      ChargeFill.Width = 15 * Math.Clamp((_controller.Battery?.Percent ?? 0) / 100.0, 0, 1);
      QuickTemperature.Text = _controller.TrayStatus.IsEmpty ? "—" : _controller.CurrentTempDisplay;
      QuickState.Text = _controller.TargetTempCelsius is <= 0 && !_controller.TrayStatus.IsEmpty
         ? "Heater off" : _controller.LiquidStateDisplay;
      QuickTarget.Text = _controller.TargetTempCelsius is <= 0 ? "Off" : _controller.TargetTempDisplay;
      QuickDecrease.IsEnabled = !_writing && _controller.TargetTempCelsius > TemperaturePreset.MinCelsius;
      QuickIncrease.IsEnabled = !_writing && _controller.TargetTempCelsius is > 0 and < TemperaturePreset.MaxCelsius;
      _refreshing = true;
      QuickHeater.IsOn = _controller.IsHeaterOn;
      _refreshing = false;
      QuickHeater.IsEnabled = !_writing && _controller.TargetTempCelsius is not null;
      QuickFahrenheit.IsChecked = _controller.TemperatureUnit == EmberTemperatureUnit.Fahrenheit;
      QuickCelsius.IsChecked = _controller.TemperatureUnit == EmberTemperatureUnit.Celsius;
      QuickCelsius.IsEnabled = QuickFahrenheit.IsEnabled = !_writing;
      PresetHeading.Text = _controller.TargetTempCelsius is <= 0 ? "Resume heating with a preset" : "Presets";
      foreach((TemperaturePreset preset, Button button, TextBlock temperature) in _presets)
      {
         button.IsEnabled = !_writing;
         string value = EmberProtocolCodec.FormatTemperature(preset.TemperatureCelsius, _controller.TemperatureUnit);
         bool active = string.Equals(value, _controller.TargetTempDisplay, StringComparison.Ordinal);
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



   /// <summary>Serialize writes and restore the last known state if the mug rejects a command.</summary>
   private async Task WriteAsync(Func<Task> command)
   {
      if(_writing || !_controller.IsConnected || _closing)
      {
         return;
      }

      _writing = true;
      QuickError.Visibility = Visibility.Collapsed;
      try
      {
         Task pending = command();
         if(!pending.IsCompleted && !_closing)
         {
            RefreshView();
         }
         await pending;
         if(!_closing && !_controller.LastWriteSucceeded)
         {
            QuickError.Text = "The mug didn’t accept that change. Try again.";
            QuickError.Visibility = Visibility.Visible;
         }
      }
      finally
      {
         _writing = false;
         if(!_closing)
         {
            RefreshView();
         }
      }
   }



   /// <summary>Send a heater command only for a user action.</summary>
   private async void Heater_Toggled(object sender, RoutedEventArgs e)
   {
      if(!_refreshing && QuickHeater.IsOn != _controller.IsHeaterOn)
      {
         await WriteAsync(() => _controller.ToggleHeaterAsync());
      }
   }



   /// <summary>Step down in the current units.</summary>
   private async void Decrease_Click(object sender, RoutedEventArgs e) => await WriteAsync(() => _controller.AdjustTargetTemperatureAsync(-1));



   /// <summary>Step up in the current units.</summary>
   private async void Increase_Click(object sender, RoutedEventArgs e) => await WriteAsync(() => _controller.AdjustTargetTemperatureAsync(1));



   /// <summary>Show both units and avoid sending a redundant command.</summary>
   private async void Unit_Click(object sender, RoutedEventArgs e)
   {
      EmberTemperatureUnit unit = ReferenceEquals(sender, QuickCelsius) ? EmberTemperatureUnit.Celsius : EmberTemperatureUnit.Fahrenheit;
      if(unit == _controller.TemperatureUnit)
      {
         RefreshView();
         return;
      }
      await WriteAsync(() => _controller.SetTemperatureUnitAsync(unit));
   }



   /// <summary>Escape dismisses the panel without affecting the mug.</summary>
   private void Flyout_KeyDown(object sender, KeyRoutedEventArgs e)
   {
      if(e.Key == VirtualKey.Escape)
      {
         e.Handled = true;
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

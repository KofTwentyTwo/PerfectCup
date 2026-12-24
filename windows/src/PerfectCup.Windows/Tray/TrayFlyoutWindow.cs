/*
 * Copyright (c) 2026 James Maes
 * SPDX-License-Identifier: MIT
 */

using System.Collections.Specialized;
using System.ComponentModel;
using System.Globalization;
using System.Runtime.InteropServices;
using KofTwentyTwo.AppKit.WinUI;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using Windows.Graphics;
using Windows.System;
using WinRT.Interop;


namespace PerfectCup.Windows.Tray;

/// <summary>Quick adjustments and fast device switching for the monitored mug.</summary>
public sealed partial class TrayFlyoutWindow : Window
{
   private const int LogicalWidth = 352;
   private readonly MugConnections _connections;
   private EmberMugController _controller;
   private TargetAdjustmentCoordinator _coordinator;
   private readonly Action _openHome;
   private readonly Action _openSettings;
   private readonly Action _openDevices;
   private readonly List<(TemperaturePreset Preset, Button Button, TextBlock Temperature)> _presets = [];
   private bool _closing;
   private bool _refreshing;
   private bool _syncingSession;
   private bool _committingUnit;
   private bool _deviceSwitcherOpen;
   private ulong? _switchingAddress;
   private string _deviceListSignature = "";
   private EmberTemperatureUnit? _pendingUnit;
   private string? _unitError;
   private string? _switchError;
   private int _pendingRefresh;
   private PointInt32 _anchor;
   private RectInt32 _workArea;



   /// <summary>Constructs the panel once so telemetry and device switches never destroy focused controls.</summary>
   public TrayFlyoutWindow(MugConnections connections, Action openHome, Action openSettings, Action openDevices)
   {
      _connections = connections ?? throw new ArgumentNullException(nameof(connections));
      _openHome = openHome ?? throw new ArgumentNullException(nameof(openHome));
      _openSettings = openSettings ?? throw new ArgumentNullException(nameof(openSettings));
      _openDevices = openDevices ?? throw new ArgumentNullException(nameof(openDevices));
      _controller = _connections.Active;
      _coordinator = _controller.CreateTargetCoordinator();
      InitializeComponent();

      BindActiveController(_controller);
      ConfigureWindowChrome();
      BuildPresetGrid();
      WireWindowLifecycle();
      _connections.Changed += OnConnectionsChanged;
   }



   /// <summary>Configures borderless always-on-top flyout chrome hidden from Alt-Tab switchers.</summary>
   private void ConfigureWindowChrome()
   {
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
   }



   /// <summary>Wires deactivation hide and close interception so pending target changes always flush.</summary>
   private void WireWindowLifecycle()
   {
      Activated += (sender, args) =>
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
   }



   /// <summary>Subscribes to the active controller and creates a coordinator scoped to its session.</summary>
   private void BindActiveController(EmberMugController controller)
   {
      _controller = controller;
      _coordinator.StateChanged -= OnCoordinatorStateChanged;
      _coordinator.Dispose();
      _coordinator = _controller.CreateTargetCoordinator();
      _coordinator.StateChanged += OnCoordinatorStateChanged;
      _controller.PropertyChanged += OnControllerPropertyChanged;
      _controller.DiscoveredMugs.CollectionChanged += OnDiscoveredMugsChanged;
   }



   /// <summary>Detaches event handlers from the previously active controller before switching sessions.</summary>
   private void UnbindActiveController()
   {
      _controller.PropertyChanged -= OnControllerPropertyChanged;
      _controller.DiscoveredMugs.CollectionChanged -= OnDiscoveredMugsChanged;
      _coordinator.StateChanged -= OnCoordinatorStateChanged;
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
      _switchError = null;
      _deviceSwitcherOpen = false;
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

      _ = _connections.RefreshPairedDevicesAsync();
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



   /// <summary>Reflow for content changes such as expanding the device switcher or reconnecting while visible.</summary>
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



   /// <summary>Release subscriptions and close the window when the app exits.</summary>
   public void ForceClose()
   {
      _closing = true;
      _connections.Changed -= OnConnectionsChanged;
      UnbindActiveController();
      _coordinator.Dispose();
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



   /// <summary>Handles coordinator optimistic state updates outside session sync.</summary>
   private void OnCoordinatorStateChanged(object? sender, EventArgs e)
   {
      if(!_syncingSession)
      {
         ScheduleRefresh();
      }
   }



   /// <summary>Rebinds the flyout in place when another mug becomes active or the device list changes.</summary>
   private void OnConnectionsChanged(object? sender, EventArgs e) => ScheduleRefresh();



   /// <summary>Refreshes the device switcher when scanning or paired-device enumeration discovers mugs.</summary>
   private void OnDiscoveredMugsChanged(object? sender, NotifyCollectionChangedEventArgs e) => ScheduleRefresh();



   /// <summary>Only touch visible controls and dispatch background BLE events to WinUI.</summary>
   private void OnControllerPropertyChanged(object? sender, PropertyChangedEventArgs e) => ScheduleRefresh();



   /// <summary>Coalesces controller, connection, and coordinator updates onto one WinUI dispatcher frame.</summary>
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
            SyncActiveController();
            SyncSessionState();
            if(AppWindow.IsVisible)
            {
               RefreshView();
            }
         }
      });
   }



   /// <summary>Rebinds controller subscriptions in place if <see cref="MugConnections.Active"/> changed.</summary>
   private void SyncActiveController()
   {
      if(ReferenceEquals(_controller, _connections.Active))
      {
         return;
      }

      UnbindActiveController();
      _pendingUnit = null;
      _unitError = null;
      BindActiveController(_connections.Active);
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



   /// <summary>Keep connection, coaster, heating, device switcher, and target states distinct without dimming controls.</summary>
   private void RefreshView()
   {
      SyncActiveController();
      SyncSessionState();
      bool connected = _controller.IsConnected;
      ConnectedControls.Visibility = Units.Visibility = ConnectedDot.Visibility = connected ? Visibility.Visible : Visibility.Collapsed;
      OfflineControls.Visibility = connected ? Visibility.Collapsed : Visibility.Visible;
      QuickMugName.Text = connected ? _controller.ConsistentMugName : AppIdentity.Info.DisplayName;
      QuickConnection.Text = _switchingAddress is not null
         ? "Switching device..."
         : connected
            ? (_controller.IsSimulated ? "Demo mug" : "Connected")
            : _controller.ConnectionState.ToString();
      PowerDetails.Visibility = connected && _controller.Battery is not null ? Visibility.Visible : Visibility.Collapsed;
      RefreshDeviceSwitcher();
      if(!connected)
      {
         QuickHint.Text = _connections.GetSwitchableDevices().Count > 0
            ? "Select a mug above or open Devices to pair a new one."
            : "Open Devices to choose a paired mug or pair a new one.";
         QuickError.Visibility = string.IsNullOrEmpty(_switchError) ? Visibility.Collapsed : Visibility.Visible;
         QuickError.Text = _switchError ?? "";
         return;
      }

      RefreshConnectedTelemetry();
   }



   /// <summary>Refreshes temperature, heater, unit toggles, error banner, and preset buttons for a connected mug.</summary>
   private void RefreshConnectedTelemetry()
   {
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

      string? errorText = _switchError ?? _coordinator.LastError ?? _unitError;
      QuickError.Text = errorText ?? "";
      QuickError.Visibility = string.IsNullOrEmpty(errorText) ? Visibility.Collapsed : Visibility.Visible;
      RefreshPresetButtons(effectiveUnit, effectiveTargetDisplay);
   }



   /// <summary>Updates the inline device switcher drawer without replacing focused items unnecessarily.</summary>
   private void RefreshDeviceSwitcher()
   {
      DeviceSwitcherPanel.Visibility = _deviceSwitcherOpen ? Visibility.Visible : Visibility.Collapsed;
      DeviceSwitchChevron.Glyph = _deviceSwitcherOpen ? "\uE70E" : "\uE70D";
      if(!_deviceSwitcherOpen)
      {
         return;
      }

      QuickScanButton.Content = _controller.IsScanning ? "Stop scan" : "Scan";
      QuickScanButton.IsEnabled = _switchingAddress is null;
      QuickDisconnectButton.Visibility = _controller.IsConnected ? Visibility.Visible : Visibility.Collapsed;
      QuickDisconnectButton.IsEnabled = _switchingAddress is null;

      IReadOnlyList<MugSwitchOption> options = _connections.GetSwitchableDevices();
      DeviceSwitchEmptyText.Visibility = options.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
      string signature = BuildDeviceListSignature(options);
      if(string.Equals(signature, _deviceListSignature, StringComparison.Ordinal))
      {
         return;
      }

      _deviceListSignature = signature;
      DeviceSwitcherList.Children.Clear();
      for(int index = 0; index < options.Count; index++)
      {
         DeviceSwitcherList.Children.Add(CreateDeviceSwitchButton(options[index], index));
      }
   }



   /// <summary>Creates one accessible device row button for the inline tray switcher.</summary>
   private Button CreateDeviceSwitchButton(MugSwitchOption option, int index)
   {
      bool isSwitchingThis = _switchingAddress == option.BluetoothAddress;
      var icon = new FontIcon
      {
         Glyph = option.IsActive ? "\uE73E" : "\uE702",
         FontSize = 12,
         VerticalAlignment = VerticalAlignment.Center,
         Foreground = (Brush)Application.Current.Resources[option.IsActive
            ? "AccentTextFillColorPrimaryBrush"
            : "TextFillColorSecondaryBrush"],
      };
      var title = new TextBlock
      {
         Text = option.Name,
         TextTrimming = TextTrimming.CharacterEllipsis,
         Style = (Style)Application.Current.Resources["BodyStrongTextBlockStyle"],
      };
      var subtitle = new TextBlock
      {
         Text = isSwitchingThis ? "Connecting..." : option.Detail,
         TextTrimming = TextTrimming.CharacterEllipsis,
         Style = (Style)Application.Current.Resources["CaptionTextBlockStyle"],
         Foreground = (Brush)Application.Current.Resources["TextFillColorSecondaryBrush"],
      };
      var textPanel = new StackPanel { Spacing = 1, Children = { title, subtitle } };
      var row = new Grid { ColumnSpacing = 8 };
      row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
      row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
      Grid.SetColumn(icon, 0);
      Grid.SetColumn(textPanel, 1);
      row.Children.Add(icon);
      row.Children.Add(textPanel);

      var button = new Button
      {
         HorizontalAlignment = HorizontalAlignment.Stretch,
         HorizontalContentAlignment = HorizontalAlignment.Stretch,
         Padding = new Thickness(8, 6, 8, 6),
         IsEnabled = _switchingAddress is null,
         Content = row,
      };
      if(option.IsActive)
      {
         button.Style = (Style)Application.Current.Resources["AccentButtonStyle"];
      }

      AutomationProperties.SetAutomationId(button, string.Create(CultureInfo.InvariantCulture, $"QuickDevice{index}"));
      AutomationProperties.SetName(button, $"{option.Name}, {option.Detail}");
      MugSwitchOption captured = option;
      button.Click += (_, _) => _ = SwitchToDeviceAsync(captured);
      return button;
   }



   /// <summary>Builds a change-detection key for the inline switcher rows.</summary>
   private string BuildDeviceListSignature(IReadOnlyList<MugSwitchOption> options)
   {
      return string.Create(
         CultureInfo.InvariantCulture,
         $"{_switchingAddress}|{string.Join("||", options.Select(item => $"{item.BluetoothAddress}:{item.Name}:{item.Detail}:{item.IsActive}"))}");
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



   /// <summary>Toggles the inline device switcher drawer and refreshes Windows-paired devices.</summary>
   private void DeviceSwitchToggle_Click(object sender, RoutedEventArgs e)
   {
      if(_closing)
      {
         return;
      }

      _deviceSwitcherOpen = !_deviceSwitcherOpen;
      _deviceListSignature = "";
      _switchError = null;
      RefreshView();
      if(_deviceSwitcherOpen)
      {
         _ = _connections.RefreshPairedDevicesAsync();
      }
   }



   /// <summary>Switches monitoring to the selected mug directly from the tray flyout.</summary>
   private async Task SwitchToDeviceAsync(MugSwitchOption option)
   {
      if(_closing || _switchingAddress is not null)
      {
         return;
      }

      if(option.IsActive)
      {
         _deviceSwitcherOpen = false;
         RefreshView();
         return;
      }

      _switchingAddress = option.BluetoothAddress;
      _switchError = null;
      _deviceListSignature = "";
      RefreshView();

      try
      {
         await _coordinator.FlushAsync();
         await _connections.ConnectAsync(option.BluetoothAddress);
         SyncActiveController();
         if(_controller.IsConnected && _controller.ConnectedAddress == option.BluetoothAddress)
         {
            _deviceSwitcherOpen = false;
         }
         else
         {
            _switchError = string.IsNullOrWhiteSpace(_controller.StatusMessage)
               ? $"Could not connect to {option.Name}."
               : _controller.StatusMessage;
         }
      }
      catch(Exception ex)
      {
         _switchError = ex.Message;
      }
      finally
      {
         _switchingAddress = null;
         _deviceListSignature = "";
         if(!_closing)
         {
            RefreshView();
         }
      }
   }



   /// <summary>Starts or stops a Bluetooth LE scan directly from the tray device switcher.</summary>
   private async void ScanDevices_Click(object sender, RoutedEventArgs e)
   {
      if(_closing || _switchingAddress is not null)
      {
         return;
      }

      _switchError = null;
      if(_controller.IsScanning)
      {
         await _controller.StopScanAsync();
      }
      else
      {
         await _controller.StartScanAsync();
      }

      if(!_closing)
      {
         _deviceListSignature = "";
         RefreshView();
      }
   }



   /// <summary>Disconnects the active mug directly from the tray device switcher.</summary>
   private async void Disconnect_Click(object sender, RoutedEventArgs e)
   {
      if(_closing || _switchingAddress is not null)
      {
         return;
      }

      await _coordinator.FlushAsync();
      await _connections.DisconnectAsync();
      _deviceSwitcherOpen = false;
      _deviceListSignature = "";
      if(!_closing)
      {
         RefreshView();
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
      _switchError = null;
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
         _switchError = null;
         double desired = QuickHeater.IsOn ? _controller.LastActiveTargetCelsius : 0;
         _ = _coordinator.RequestTargetAsync(desired);
      }
   }



   /// <summary>Step down in the active display unit without pausing or darkening the flyout.</summary>
   private void Decrease_Click(object sender, RoutedEventArgs e)
   {
      _unitError = null;
      _switchError = null;
      _ = _coordinator.Step(-1, _pendingUnit ?? _controller.TemperatureUnit);
   }



   /// <summary>Step up in the active display unit without pausing or darkening the flyout.</summary>
   private void Increase_Click(object sender, RoutedEventArgs e)
   {
      _unitError = null;
      _switchError = null;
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
      _switchError = null;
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



   /// <summary>Escape closes the device switcher first, or dismisses the panel after flushing pending changes.</summary>
   private void Flyout_KeyDown(object sender, KeyRoutedEventArgs e)
   {
      if(e.Key == VirtualKey.Escape)
      {
         e.Handled = true;
         if(_deviceSwitcherOpen)
         {
            _deviceSwitcherOpen = false;
            RefreshView();
            return;
         }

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

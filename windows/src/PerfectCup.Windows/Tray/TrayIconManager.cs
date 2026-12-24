/*
 * Copyright (c) 2026 James Maes
 * SPDX-License-Identifier: MIT
 */

using System.Globalization;
using System.Runtime.InteropServices;


namespace PerfectCup.Windows.Tray;

/// <summary>
/// Native Win32 system tray icon (<c>Shell_NotifyIconW</c>) with a dynamically rendered 32x32
/// pixel-crisp temperature badge, hover tooltip, left-click flyout trigger, and right-click context menu.
/// Uses only built-in Windows APIs (zero extra runtime dependencies).
/// </summary>
public sealed partial class TrayIconManager : IDisposable
{
   private const uint WmApp = 0x8000;
   private const uint WmTrayIcon = WmApp + 1;
   private const uint WmLButtonUp = 0x0202;
   private const uint WmLButtonDblClk = 0x0203;
   private const uint WmRButtonUp = 0x0205;
   private const uint WmContextMenu = 0x007B;

   private const uint NimAdd = 0x00000000;
   private const uint NimModify = 0x00000001;
   private const uint NimDelete = 0x00000002;
   private const uint NifMessage = 0x00000001;
   private const uint NifIcon = 0x00000002;
   private const uint NifTip = 0x00000004;
   private const uint NifInfo = 0x00000010;
   private const uint NiifInfo = 0x00000001;

   private const uint MfString = 0x00000000;
   private const uint MfGrayed = 0x00000001;
   private const uint MfChecked = 0x00000008;
   private const uint MfPopup = 0x00000010;
   private const uint MfSeparator = 0x00000800;
   private const uint TpmReturnCmd = 0x0100;
   private const uint TpmRightButton = 0x0002;
   private const uint TpmBottomAlign = 0x0020;

   private const uint CmdQuickControls = 1001;
   private const uint CmdOpenMain = 1002;
   private const uint CmdRefresh = 1003;
   private const uint CmdHeaterOff = 1004;
   private const uint CmdToggleConnection = 1005;
   private const uint CmdExit = 1006;
   private const uint CmdManageDevices = 1007;
   private const uint CmdSwitchDeviceBase = 2000;
   private const int MaxSwitchMenuItems = 20;

   private const int IconSize = 32;

   private delegate nint WndProcDelegate(nint hwnd, uint msg, nuint wParam, nint lParam);

   private readonly WndProcDelegate _wndProc;
   private readonly uint _taskbarCreatedMessage;
   private readonly nint _hwnd;
   private readonly string _className;
   private nint _currentIcon;
   private TrayStatusInfo _status;
   private bool _iconAdded;
   private bool _disposed;



   /// <summary>Creates the hidden message window and registers the system tray icon.</summary>
   public TrayIconManager(TrayStatusInfo initialStatus)
   {
      ArgumentNullException.ThrowIfNull(initialStatus);
      _status = initialStatus;
      _wndProc = WindowProc;
      _taskbarCreatedMessage = RegisterWindowMessage("TaskbarCreated");
      _className = "PerfectCupTrayHost_" + Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture);

      if(TestDesktop.Requested is not null)
      {
         return;
      }

      var wndClass = new WndClassEx
      {
         CbSize = (uint)Marshal.SizeOf<WndClassEx>(),
         LpfnWndProc = Marshal.GetFunctionPointerForDelegate(_wndProc),
         HInstance = GetModuleHandle(null),
         LpszClassName = _className,
      };

      RegisterClassEx(ref wndClass);
      // Hidden top-level window (hWndParent = 0) so Explorer's TaskbarCreated broadcast is delivered.
      _hwnd = CreateWindowEx(0, _className, "", 0, 0, 0, 0, 0, 0, 0, wndClass.HInstance, 0);

      Update(initialStatus);
   }



   /// <summary>Raised when the user left-clicks the tray icon or selects Quick Controls.</summary>
   public event EventHandler? QuickControlsRequested;

   /// <summary>Raised when the user double-clicks the tray icon or selects Open PerfectCup.</summary>
   public event EventHandler? OpenMainWindowRequested;

   /// <summary>Raised when the user selects Refresh Mug State from the tray menu.</summary>
   public event EventHandler? RefreshRequested;

   /// <summary>Raised when the user selects Heater Off from the tray menu.</summary>
   public event EventHandler? HeaterOffRequested;

   /// <summary>Raised when the user selects Connect or Disconnect from the tray menu.</summary>
   public event EventHandler? ToggleConnectionRequested;

   /// <summary>Raised when the user picks a mug from the Switch Device tray submenu.</summary>
   public event EventHandler<DeviceSwitchRequestedEventArgs>? DeviceSwitchRequested;

   /// <summary>Raised when the user selects Manage Devices from the Switch Device tray submenu.</summary>
   public event EventHandler? ManageDevicesRequested;

   /// <summary>Raised when the user selects Exit from the tray menu.</summary>
   public event EventHandler? ExitRequested;

   /// <summary>Callback supplying the current switchable mugs when building the right-click context menu.</summary>
   public Func<IReadOnlyList<MugSwitchOption>>? SwitchableDevicesProvider { get; set; }



   /// <summary>Updates the tray icon badge bitmap and hover tooltip from the latest mug state.</summary>
   public void Update(TrayStatusInfo status)
   {
      ArgumentNullException.ThrowIfNull(status);
      if(_disposed || _hwnd == 0)
      {
         return;
      }

      _status = status;
      nint newIcon = CreateBadgeIcon(status);
      if(newIcon == 0)
      {
         return;
      }

      var data = new NotifyIconData
      {
         CbSize = (uint)Marshal.SizeOf<NotifyIconData>(),
         HWnd = _hwnd,
         UId = 1,
         UFlags = NifMessage | NifIcon | NifTip,
         UCallbackMessage = WmTrayIcon,
         HIcon = newIcon,
         SzTip = status.TooltipText.Length <= 127 ? status.TooltipText : status.TooltipText[..127],
      };

      uint action = _iconAdded ? NimModify : NimAdd;
      if(Shell_NotifyIcon(action, ref data))
      {
         _iconAdded = true;
      }
      else if(action == NimModify && Shell_NotifyIcon(NimAdd, ref data))
      {
         _iconAdded = true;
      }

      if(_currentIcon != 0)
      {
         DestroyIcon(_currentIcon);
      }

      _currentIcon = newIcon;
   }



   /// <summary>Displays a native Windows tray balloon/toast notification via <c>Shell_NotifyIconW</c>.</summary>
   public void ShowNotification(string title, string message)
   {
      if(_disposed || _hwnd == 0 || !_iconAdded)
      {
         return;
      }

      var data = new NotifyIconData
      {
         CbSize = (uint)Marshal.SizeOf<NotifyIconData>(),
         HWnd = _hwnd,
         UId = 1,
         UFlags = NifInfo,
         SzInfoTitle = title.Length <= 63 ? title : title[..63],
         SzInfo = message.Length <= 255 ? message : message[..255],
         DwInfoFlags = NiifInfo,
      };
      _ = Shell_NotifyIcon(NimModify, ref data);
   }



   /// <summary>Removes the tray icon and destroys the message window and GDI icon handle.</summary>
   public void Dispose()
   {
      if(_disposed)
      {
         return;
      }

      _disposed = true;
      if(_iconAdded && _hwnd != 0)
      {
         var data = new NotifyIconData
         {
            CbSize = (uint)Marshal.SizeOf<NotifyIconData>(),
            HWnd = _hwnd,
            UId = 1,
         };
         Shell_NotifyIcon(NimDelete, ref data);
         _iconAdded = false;
      }

      if(_currentIcon != 0)
      {
         DestroyIcon(_currentIcon);
         _currentIcon = 0;
      }

      if(_hwnd != 0)
      {
         DestroyWindow(_hwnd);
      }

      UnregisterClass(_className, GetModuleHandle(null));
   }



   /// <summary>Handles tray mouse callbacks and explorer.exe taskbar recreation notifications.</summary>
   private nint WindowProc(nint hwnd, uint msg, nuint wParam, nint lParam)
   {
      if(msg == WmTrayIcon)
      {
         uint mouseEvent = (uint)(lParam.ToInt64() & 0xFFFF);
         if(mouseEvent == WmLButtonUp)
         {
            QuickControlsRequested?.Invoke(this, EventArgs.Empty);
         }
         else if(mouseEvent == WmLButtonDblClk)
         {
            OpenMainWindowRequested?.Invoke(this, EventArgs.Empty);
         }
         else if(mouseEvent is WmRButtonUp or WmContextMenu)
         {
            ShowContextMenu();
         }

         return 0;
      }

      if(_taskbarCreatedMessage != 0 && msg == _taskbarCreatedMessage)
      {
         _iconAdded = false;
         Update(_status);
         return 0;
      }

      return DefWindowProc(hwnd, msg, wParam, lParam);
   }



   /// <summary>Displays the native Win32 context menu at the cursor position.</summary>
   private void ShowContextMenu()
   {
      nint menu = CreatePopupMenu();
      if(menu == 0)
      {
         return;
      }

      try
      {
         IReadOnlyList<MugSwitchOption> switchable = (SwitchableDevicesProvider?.Invoke() ?? []).Take(MaxSwitchMenuItems).ToArray();
         AppendMenu(menu, MfString | MfGrayed, 0, EscapeMenuText(_status.TooltipText));
         AppendMenu(menu, MfSeparator, 0, null);
         AppendMenu(menu, MfString, CmdQuickControls, "Quick Controls");
         AppendMenu(menu, MfString, CmdOpenMain, "Open PerfectCup");
         AppendSwitchDeviceSubmenu(menu, switchable);
         AppendMenu(menu, MfSeparator, 0, null);

         if(_status.IsConnected)
         {
            AppendMenu(menu, MfString, CmdRefresh, "Refresh Mug State");
            AppendMenu(menu, MfString, CmdHeaterOff, "Turn Heater Off");
            AppendMenu(menu, MfString, CmdToggleConnection, "Disconnect");
         }
         else
         {
            AppendMenu(menu, MfString, CmdToggleConnection, "Scan && connect");
         }

         AppendMenu(menu, MfSeparator, 0, null);
         AppendMenu(menu, MfString, CmdExit, "Exit PerfectCup");

         SetForegroundWindow(_hwnd);
         GetCursorPos(out Point cursor);
         uint selected = TrackPopupMenuEx(menu, TpmReturnCmd | TpmRightButton | TpmBottomAlign, cursor.X, cursor.Y, _hwnd, 0);
         PostMessage(_hwnd, 0, 0, 0);

         DispatchContextMenuSelection(selected, switchable);
      }
      finally
      {
         DestroyMenu(menu);
      }
   }



   /// <summary>Appends the Switch Device submenu listing connected, paired, and saved mugs.</summary>
   private static void AppendSwitchDeviceSubmenu(nint parentMenu, IReadOnlyList<MugSwitchOption> devices)
   {
      nint submenu = CreatePopupMenu();
      if(submenu == 0)
      {
         return;
      }

      if(devices.Count == 0)
      {
         AppendMenu(submenu, MfString | MfGrayed, 0, "No mugs found");
      }
      else
      {
         for(int index = 0; index < devices.Count; index++)
         {
            MugSwitchOption option = devices[index];
            uint flags = MfString | (option.IsActive ? MfChecked : 0u);
            string label = EscapeMenuText($"{option.Name} ({option.Detail})");
            AppendMenu(submenu, flags, CmdSwitchDeviceBase + (uint)index, label);
         }
      }

      AppendMenu(submenu, MfSeparator, 0, null);
      AppendMenu(submenu, MfString, CmdManageDevices, "Manage Devices...");

      if(!AppendMenu(parentMenu, MfPopup, (nuint)submenu, "Switch Device"))
      {
         DestroyMenu(submenu);
      }
   }



   /// <summary>Routes a selected Win32 context menu command ID to the matching event.</summary>
   private void DispatchContextMenuSelection(uint selected, IReadOnlyList<MugSwitchOption> switchable)
   {
      if(selected >= CmdSwitchDeviceBase && selected < CmdSwitchDeviceBase + (uint)switchable.Count)
      {
         MugSwitchOption chosen = switchable[(int)(selected - CmdSwitchDeviceBase)];
         if(!chosen.IsActive)
         {
            DeviceSwitchRequested?.Invoke(this, new DeviceSwitchRequestedEventArgs(chosen.BluetoothAddress));
         }

         return;
      }

      switch(selected)
      {
         case CmdQuickControls:
            QuickControlsRequested?.Invoke(this, EventArgs.Empty);
            break;
         case CmdOpenMain:
            OpenMainWindowRequested?.Invoke(this, EventArgs.Empty);
            break;
         case CmdManageDevices:
            ManageDevicesRequested?.Invoke(this, EventArgs.Empty);
            break;
         case CmdRefresh:
            RefreshRequested?.Invoke(this, EventArgs.Empty);
            break;
         case CmdHeaterOff:
            HeaterOffRequested?.Invoke(this, EventArgs.Empty);
            break;
         case CmdToggleConnection:
            ToggleConnectionRequested?.Invoke(this, EventArgs.Empty);
            break;
         case CmdExit:
            ExitRequested?.Invoke(this, EventArgs.Empty);
            break;
      }
   }



   /// <summary>Escapes ampersands so Win32 menus display literal mug names instead of accelerator underscores.</summary>
   private static string EscapeMenuText(string text) => text.Replace("&", "&&", StringComparison.Ordinal);



   /// <summary>Renders a 32x32 BGRA rounded badge icon with the current temperature or status text.</summary>
   private static nint CreateBadgeIcon(TrayStatusInfo status)
   {
      uint[] pixels = new uint[IconSize * IconSize];
      uint background = ParseArgb(status.AccentHex, 0xFF64748Bu);
      uint border = DarkenArgb(background);
      uint textColor = 0xFFFFFFFFu;

      for(int y = 0; y < IconSize; y++)
      {
         for(int x = 0; x < IconSize; x++)
         {
            if(!IsInsideRoundedRect(x, y, IconSize, IconSize, radius: 7))
            {
               continue;
            }

            bool isBorder = !IsInsideRoundedRect(x, y, IconSize, IconSize, radius: 6, inset: 1);
            pixels[(y * IconSize) + x] = isBorder ? border : background;
         }
      }

      DrawBadgeText(pixels, status.BadgeText, textColor);

      return CreateIconFromBgraPixels(pixels, IconSize, IconSize);
   }



   /// <summary>Draws up to 3 centered pixel-crisp characters into the 32x32 BGRA pixel array.</summary>
   private static void DrawBadgeText(uint[] pixels, string text, uint color)
   {
      string label = string.IsNullOrWhiteSpace(text) ? "--" : text.Trim();
      if(label.Length > 3)
      {
         label = label[..3];
      }

      const int Scale = 2;
      const int Spacing = 2;
      int glyphWidth = label.Length <= 2 ? 5 : 3;
      const int GlyphHeight = 7;
      int totalWidth = (label.Length * glyphWidth * Scale) + ((label.Length - 1) * Spacing);
      int startX = (IconSize - totalWidth) / 2;
      int startY = (IconSize - (GlyphHeight * Scale)) / 2;

      for(int index = 0; index < label.Length; index++)
      {
         byte[] rows = label.Length <= 2
            ? GetGlyph5x7(label[index])
            : GetGlyph3x7(label[index]);
         int originX = startX + (index * ((glyphWidth * Scale) + Spacing));

         for(int row = 0; row < GlyphHeight; row++)
         {
            byte bits = rows[row];
            for(int col = 0; col < glyphWidth; col++)
            {
               if(((bits >> (glyphWidth - 1 - col)) & 1) == 0)
               {
                  continue;
               }

               for(int sy = 0; sy < Scale; sy++)
               {
                  for(int sx = 0; sx < Scale; sx++)
                  {
                     int px = originX + (col * Scale) + sx;
                     int py = startY + (row * Scale) + sy;
                     if(px >= 0 && px < IconSize && py >= 0 && py < IconSize)
                     {
                        pixels[(py * IconSize) + px] = color;
                     }
                  }
               }
            }
         }
      }
   }



   /// <summary>Converts a 32x32 top-down BGRA pixel buffer into a Win32 HICON handle.</summary>
   private static nint CreateIconFromBgraPixels(uint[] pixels, int width, int height)
   {
      var header = new BitmapInfoHeader
      {
         BiSize = (uint)Marshal.SizeOf<BitmapInfoHeader>(),
         BiWidth = width,
         BiHeight = -height,
         BiPlanes = 1,
         BiBitCount = 32,
         BiCompression = 0,
      };

      nint screenDc = GetDC(0);
      nint colorBitmap = 0;
      nint maskBitmap = 0;
      try
      {
         colorBitmap = CreateDIBSection(screenDc, ref header, 0, out nint bits, 0, 0);
         if(colorBitmap == 0 || bits == 0)
         {
            return 0;
         }

         int[] signedPixels = new int[pixels.Length];
         Buffer.BlockCopy(pixels, 0, signedPixels, 0, pixels.Length * sizeof(uint));
         Marshal.Copy(signedPixels, 0, bits, signedPixels.Length);

         maskBitmap = CreateBitmap(width, height, 1, 1, 0);
         var iconInfo = new IconInfo
         {
            FIcon = true,
            HbmMask = maskBitmap,
            HbmColor = colorBitmap,
         };
         return CreateIconIndirect(ref iconInfo);
      }
      finally
      {
         if(colorBitmap != 0)
         {
            DeleteObject(colorBitmap);
         }

         if(maskBitmap != 0)
         {
            DeleteObject(maskBitmap);
         }

         if(screenDc != 0)
         {
            _ = ReleaseDC(0, screenDc);
         }
      }
   }



   /// <summary>Tests whether a pixel coordinate lies inside a rounded rectangle.</summary>
   private static bool IsInsideRoundedRect(int x, int y, int width, int height, int radius, int inset = 0)
   {
      int left = inset;
      int top = inset;
      int right = width - 1 - inset;
      int bottom = height - 1 - inset;
      if(x < left || x > right || y < top || y > bottom)
      {
         return false;
      }

      int cx = x < left + radius ? left + radius : (x > right - radius ? right - radius : x);
      int cy = y < top + radius ? top + radius : (y > bottom - radius ? bottom - radius : y);
      int dx = x - cx;
      int dy = y - cy;
      return (dx * dx) + (dy * dy) <= radius * radius;
   }



   /// <summary>Parses a #RRGGBB hex string into a 32-bit ARGB pixel value.</summary>
   private static uint ParseArgb(string hex, uint fallback)
   {
      ReadOnlySpan<char> span = hex.AsSpan().TrimStart('#');
      if(span.Length == 6 && uint.TryParse(span, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint rgb))
      {
         return 0xFF000000u | rgb;
      }

      return fallback;
   }



   /// <summary>Computes a slightly darker border colour from an ARGB fill colour.</summary>
   private static uint DarkenArgb(uint argb)
   {
      byte r = (byte)(((argb >> 16) & 0xFF) * 7 / 10);
      byte g = (byte)(((argb >> 8) & 0xFF) * 7 / 10);
      byte b = (byte)((argb & 0xFF) * 7 / 10);
      return 0xFF000000u | ((uint)r << 16) | ((uint)g << 8) | b;
   }



   /// <summary>Returns a 5x7 bitmap glyph for crisp 2-character tray readouts (Celsius or "--").</summary>
   private static byte[] GetGlyph5x7(char c) => c switch
   {
      '0' => [0b01110, 0b10001, 0b10011, 0b10101, 0b11001, 0b10001, 0b01110],
      '1' => [0b00100, 0b01100, 0b00100, 0b00100, 0b00100, 0b00100, 0b01110],
      '2' => [0b01110, 0b10001, 0b00001, 0b00110, 0b01000, 0b10000, 0b11111],
      '3' => [0b11110, 0b00001, 0b00001, 0b01110, 0b00001, 0b00001, 0b11110],
      '4' => [0b00010, 0b00110, 0b01010, 0b10010, 0b11111, 0b00010, 0b00010],
      '5' => [0b11111, 0b10000, 0b11110, 0b00001, 0b00001, 0b10001, 0b01110],
      '6' => [0b01110, 0b10000, 0b11110, 0b10001, 0b10001, 0b10001, 0b01110],
      '7' => [0b11111, 0b00001, 0b00010, 0b00100, 0b01000, 0b01000, 0b01000],
      '8' => [0b01110, 0b10001, 0b10001, 0b01110, 0b10001, 0b10001, 0b01110],
      '9' => [0b01110, 0b10001, 0b10001, 0b01111, 0b00001, 0b00001, 0b01110],
      '-' => [0b00000, 0b00000, 0b00000, 0b11111, 0b00000, 0b00000, 0b00000],
      _ => [0b00000, 0b00000, 0b00000, 0b00000, 0b00000, 0b00000, 0b00000],
   };



   /// <summary>Returns a compact 3x7 bitmap glyph for 3-digit Fahrenheit tray readouts (e.g. "135").</summary>
   private static byte[] GetGlyph3x7(char c) => c switch
   {
      '0' => [0b111, 0b101, 0b101, 0b101, 0b101, 0b101, 0b111],
      '1' => [0b010, 0b110, 0b010, 0b010, 0b010, 0b010, 0b111],
      '2' => [0b111, 0b001, 0b001, 0b111, 0b100, 0b100, 0b111],
      '3' => [0b111, 0b001, 0b001, 0b111, 0b001, 0b001, 0b111],
      '4' => [0b101, 0b101, 0b101, 0b111, 0b001, 0b001, 0b001],
      '5' => [0b111, 0b100, 0b100, 0b111, 0b001, 0b001, 0b111],
      '6' => [0b111, 0b100, 0b100, 0b111, 0b101, 0b101, 0b111],
      '7' => [0b111, 0b001, 0b001, 0b001, 0b010, 0b010, 0b010],
      '8' => [0b111, 0b101, 0b101, 0b111, 0b101, 0b101, 0b111],
      '9' => [0b111, 0b101, 0b101, 0b111, 0b001, 0b001, 0b111],
      '-' => [0b000, 0b000, 0b000, 0b111, 0b000, 0b000, 0b000],
      _ => [0b000, 0b000, 0b000, 0b000, 0b000, 0b000, 0b000],
   };



   [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
   private struct WndClassEx
   {
      public uint CbSize;
      public uint Style;
      public nint LpfnWndProc;
      public int CbClsExtra;
      public int CbWndExtra;
      public nint HInstance;
      public nint HIcon;
      public nint HCursor;
      public nint HbrBackground;
      public string? LpszMenuName;
      public string LpszClassName;
      public nint HIconSm;
   }



   [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
   private struct NotifyIconData
   {
      public uint CbSize;
      public nint HWnd;
      public uint UId;
      public uint UFlags;
      public uint UCallbackMessage;
      public nint HIcon;
      [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
      public string SzTip;
      public uint DwState;
      public uint DwStateMask;
      [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
      public string SzInfo;
      public uint UTimeoutOrVersion;
      [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
      public string SzInfoTitle;
      public uint DwInfoFlags;
      public Guid GuidItem;
      public nint HBalloonIcon;
   }



   [StructLayout(LayoutKind.Sequential)]
   private struct Point
   {
      public int X;
      public int Y;
   }



   [StructLayout(LayoutKind.Sequential)]
   private struct BitmapInfoHeader
   {
      public uint BiSize;
      public int BiWidth;
      public int BiHeight;
      public ushort BiPlanes;
      public ushort BiBitCount;
      public uint BiCompression;
      public uint BiSizeImage;
      public int BiXPelsPerMeter;
      public int BiYPelsPerMeter;
      public uint BiClrUsed;
      public uint BiClrImportant;
   }



   [StructLayout(LayoutKind.Sequential)]
   private struct IconInfo
   {
      [MarshalAs(UnmanagedType.Bool)]
      public bool FIcon;
      public int XHotspot;
      public int YHotspot;
      public nint HbmMask;
      public nint HbmColor;
   }



   [DllImport("shell32.dll", CharSet = CharSet.Unicode, EntryPoint = "Shell_NotifyIconW", SetLastError = true)]
   [return: MarshalAs(UnmanagedType.Bool)]
   private static extern bool Shell_NotifyIcon(uint dwMessage, ref NotifyIconData lpData);

   [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "RegisterWindowMessageW", SetLastError = true)]
   private static extern uint RegisterWindowMessage(string lpString);

   [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "RegisterClassExW", SetLastError = true)]
   private static extern ushort RegisterClassEx(ref WndClassEx lpwcx);

   [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "UnregisterClassW", SetLastError = true)]
   [return: MarshalAs(UnmanagedType.Bool)]
   private static extern bool UnregisterClass(string lpClassName, nint hInstance);

   [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "CreateWindowExW", SetLastError = true)]
   private static extern nint CreateWindowEx(
      uint dwExStyle,
      string lpClassName,
      string lpWindowName,
      uint dwStyle,
      int x,
      int y,
      int nWidth,
      int nHeight,
      nint hWndParent,
      nint hMenu,
      nint hInstance,
      nint lpParam);

   [DllImport("user32.dll", SetLastError = true)]
   [return: MarshalAs(UnmanagedType.Bool)]
   private static extern bool DestroyWindow(nint hWnd);

   [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "DefWindowProcW")]
   private static extern nint DefWindowProc(nint hWnd, uint msg, nuint wParam, nint lParam);

   [DllImport("user32.dll", SetLastError = true)]
   private static extern nint CreatePopupMenu();

   [DllImport("user32.dll", SetLastError = true)]
   [return: MarshalAs(UnmanagedType.Bool)]
   private static extern bool DestroyMenu(nint hMenu);

   [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "AppendMenuW", SetLastError = true)]
   [return: MarshalAs(UnmanagedType.Bool)]
   private static extern bool AppendMenu(nint hMenu, uint uFlags, nuint uIdNewItem, string? lpNewItem);

   [DllImport("user32.dll", SetLastError = true)]
   private static extern uint TrackPopupMenuEx(nint hMenu, uint uFlags, int x, int y, nint hWnd, nint lptpm);

   [DllImport("user32.dll", SetLastError = true)]
   [return: MarshalAs(UnmanagedType.Bool)]
   private static extern bool SetForegroundWindow(nint hWnd);

   [DllImport("user32.dll", SetLastError = true)]
   [return: MarshalAs(UnmanagedType.Bool)]
   private static extern bool GetCursorPos(out Point lpPoint);

   [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "PostMessageW", SetLastError = true)]
   [return: MarshalAs(UnmanagedType.Bool)]
   private static extern bool PostMessage(nint hWnd, uint msg, nuint wParam, nint lParam);

   [DllImport("user32.dll", SetLastError = true)]
   private static extern nint GetDC(nint hWnd);

   [DllImport("user32.dll", SetLastError = true)]
   private static extern int ReleaseDC(nint hWnd, nint hDc);

   [DllImport("user32.dll", SetLastError = true)]
   private static extern nint CreateIconIndirect(ref IconInfo piconinfo);

   [DllImport("user32.dll", SetLastError = true)]
   [return: MarshalAs(UnmanagedType.Bool)]
   private static extern bool DestroyIcon(nint hIcon);

   [DllImport("gdi32.dll", SetLastError = true)]
   private static extern nint CreateDIBSection(nint hdc, ref BitmapInfoHeader pbmi, uint usage, out nint ppvBits, nint hSection, uint offset);

   [DllImport("gdi32.dll", SetLastError = true)]
   private static extern nint CreateBitmap(int nWidth, int nHeight, uint nPlanes, uint nBitCount, nint lpBits);

   [DllImport("gdi32.dll", SetLastError = true)]
   [return: MarshalAs(UnmanagedType.Bool)]
   private static extern bool DeleteObject(nint ho);

   [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetModuleHandleW", SetLastError = true)]
   private static extern nint GetModuleHandle(string? lpModuleName);
}

/*
 * Copyright (c) 2026 James Maes
 * SPDX-License-Identifier: MIT
 */

using System.Security;
using Microsoft.Windows.AppNotifications;
using PerfectCup.Windows.Tray;


namespace PerfectCup.Windows;

/// <summary>
/// Delivers <see cref="MugAlert"/> messages as native Windows notifications, preferring
/// Windows App SDK <see cref="AppNotificationManager"/> and falling back cleanly to
/// <see cref="TrayIconManager.ShowNotification"/> in unpackaged or restricted environments.
/// </summary>
internal sealed class ToastNotifier : IDisposable
{
   private readonly TrayIconManager _trayFallback;
   private bool _registered;
   private bool _disposed;



   /// <summary>Initializes toast notification delivery with a native tray fallback.</summary>
   internal ToastNotifier(TrayIconManager trayFallback)
   {
      ArgumentNullException.ThrowIfNull(trayFallback);
      _trayFallback = trayFallback;
      if(TestDesktop.Requested is not null)
      {
         return;
      }

      try
      {
         AppNotificationManager.Default.Register();
         _registered = true;
      }
      catch(Exception)
      {
         // Unpackaged builds without notification registration use the native Shell_NotifyIconW toast fallback.
      }
   }



   /// <summary>Shows a native Windows toast notification for <paramref name="alert"/>.</summary>
   internal void Show(MugAlert alert)
   {
      ArgumentNullException.ThrowIfNull(alert);
      if(_disposed)
      {
         return;
      }

      if(_registered)
      {
         try
         {
            string title = SecurityElement.Escape(alert.Title) ?? "";
            string message = SecurityElement.Escape(alert.Message) ?? "";
            string xml = $"""
               <toast>
                  <visual>
                     <binding template="ToastGeneric">
                        <text>{title}</text>
                        <text>{message}</text>
                     </binding>
                  </visual>
               </toast>
               """;
            AppNotificationManager.Default.Show(new AppNotification(xml));
            return;
         }
         catch(Exception)
         {
            // Fall through to native Shell_NotifyIconW notification below.
         }
      }

      _trayFallback.ShowNotification(alert.Title, alert.Message);
   }



   /// <summary>Unregisters notification callbacks during clean shutdown.</summary>
   public void Dispose()
   {
      if(_disposed)
      {
         return;
      }

      _disposed = true;
      if(_registered)
      {
         try
         {
            AppNotificationManager.Default.Unregister();
         }
         catch(Exception)
         {
            // Shutdown cleanup only; OS reclaims registration when the process exits.
         }

         _registered = false;
      }
   }
}

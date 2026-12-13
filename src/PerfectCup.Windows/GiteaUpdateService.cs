/*
 * Copyright (c) 2026 James Maes
 * SPDX-License-Identifier: MIT
 */

using System.Reflection;
using KofTwentyTwo.AppKit;
using KofTwentyTwo.AppKit.Updates;
using Velopack;
using Velopack.Sources;


namespace PerfectCup.Windows;

/// <summary>
/// Self-update service backed by Velopack's <see cref="GiteaSource"/> against the public
/// Gitea repository (<c>https://git.kof22.com/KofTwentyTwo/PerfectCup.Windows</c>).
/// Prerelease builds follow the <c>dev</c> channel; stable builds follow <c>stable</c>.
/// </summary>
internal sealed class GiteaUpdateService : IUpdateService
{
   private readonly Uri _repositoryUrl;
   private readonly bool _includePrereleases;
   private UpdateManager? _manager;
   private UpdateInfo? _pendingUpdate;



   /// <summary>Creates a Gitea-backed Velopack update service for <paramref name="repositoryUrl"/>.</summary>
   internal GiteaUpdateService(Uri repositoryUrl)
   {
      ArgumentNullException.ThrowIfNull(repositoryUrl);
      _repositoryUrl = repositoryUrl;
      _includePrereleases = Assembly.GetEntryAssembly() is { } entry && BuildVersion.IsPrerelease(entry);
   }



   /// <inheritdoc/>
   public bool IsSupported
   {
      get
      {
         try
         {
            return GetManager().IsInstalled;
         }
         catch(Exception)
         {
            return false;
         }
      }
   }



   /// <inheritdoc/>
   public string? CurrentVersion
   {
      get
      {
         try
         {
            return GetManager().CurrentVersion?.ToString();
         }
         catch(Exception)
         {
            return null;
         }
      }
   }



   /// <inheritdoc/>
   public async Task<UpdateCheckResult> CheckAsync(CancellationToken cancellationToken = default)
   {
      _pendingUpdate = null;
      try
      {
         UpdateManager manager = GetManager();
         if(!manager.IsInstalled)
         {
            return UpdateCheckResult.Failed("Updates are only available in installed builds.");
         }

         UpdateInfo? update = await manager.CheckForUpdatesAsync().WaitAsync(cancellationToken).ConfigureAwait(false);
         _pendingUpdate = update;
         return update is null
            ? UpdateCheckResult.UpToDate
            : UpdateCheckResult.Available(update.TargetFullRelease.Version.ToString());
      }
      catch(Exception ex) when(ex is not OperationCanceledException)
      {
         return UpdateCheckResult.Failed(ex.Message);
      }
   }



   /// <inheritdoc/>
   public async Task<string?> DownloadAndApplyAsync(IProgress<int>? progress = null, CancellationToken cancellationToken = default)
   {
      UpdateManager? manager = _manager;
      UpdateInfo? update = _pendingUpdate;
      if(manager is null || update is null)
      {
         return "No update is ready to install; check for updates first.";
      }

      try
      {
         await manager.DownloadUpdatesAsync(
            update,
            progress is null ? null : progress.Report,
            cancellationToken).ConfigureAwait(false);
         manager.ApplyUpdatesAndRestart(update.TargetFullRelease);
         return null;
      }
      catch(Exception ex) when(ex is not OperationCanceledException)
      {
         return ex.Message;
      }
   }



   /// <summary>Creates the Velopack <see cref="UpdateManager"/> lazily over the anonymous public Gitea feed.</summary>
   private UpdateManager GetManager()
      => _manager ??= new UpdateManager(new GiteaSource(_repositoryUrl.ToString(), accessToken: null, prerelease: _includePrereleases));
}

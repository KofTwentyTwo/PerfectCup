#Requires -Version 7.4
# Copyright (c) 2026 James Maes (KofTwentyTwo)
# SPDX-License-Identifier: MIT

<#
.SYNOPSIS
Generates a Homebrew Cask manifest (Casks/perfectcup.rb) for KofTwentyTwo/homebrew-tap from a signed macOS DMG.
#>
[CmdletBinding(SupportsShouldProcess)]
param(
   [Parameter(Mandatory)] [ValidatePattern('^(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)$')] [string] $Version,
   [Parameter(Mandatory)] [ValidatePattern('^[0-9a-f]{64}$')] [string] $Sha256,
   [ValidatePattern('^[A-Za-z0-9][A-Za-z0-9-]*/[A-Za-z0-9_.-]+$')] [string] $Repository = 'KofTwentyTwo/PerfectCup',
   [ValidatePattern('^https://[A-Za-z0-9.-]+$')] [string] $HostUrl = 'https://git.kof22.com',
   [string] $OutputPath = 'artifacts/distribution/homebrew/Casks/perfectcup.rb'
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$cask = @"
cask "perfectcup" do
  version "$Version"
  sha256 "$Sha256"

  url "$HostUrl/$Repository/releases/download/v#{version}/PerfectCup-#{version}-macos-arm64.dmg"
  name "PerfectCup"
  desc "Monitor, control, and inspect your Ember Bluetooth LE smart mug"
  homepage "$HostUrl/$Repository"

  depends_on macos: ">= :sonoma"
  depends_on arch: :arm64

  app "PerfectCup.app"
  binary "#{appdir}/PerfectCup.app/Contents/Helpers/perfectcup"

  uninstall quit: "com.kof22.PerfectCup"

  zap trash: [
    "~/Library/Application Support/PerfectCup",
    "~/Library/Caches/com.kof22.PerfectCup",
    "~/Library/Containers/com.kof22.PerfectCup",
    "~/Library/Preferences/com.kof22.PerfectCup.plist",
    "~/Library/Saved Application State/com.kof22.PerfectCup.savedState",
  ]
end
"@

$resolvedOut = $ExecutionContext.SessionState.Path.GetUnresolvedProviderPathFromPSPath($OutputPath)
if($PSCmdlet.ShouldProcess($resolvedOut, "Write Homebrew Cask perfectcup.rb for $Version"))
{
   New-Item -ItemType Directory -Force -Path (Split-Path -Parent $resolvedOut) | Out-Null
   [IO.File]::WriteAllText($resolvedOut, ($cask -replace "`r`n", "`n") + "`n", [Text.UTF8Encoding]::new($false))
}

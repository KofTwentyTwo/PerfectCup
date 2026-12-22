#Requires -Version 7.4
# Copyright (c) 2026 James Maes
# SPDX-License-Identifier: MIT
<#
.SYNOPSIS
Rejects application release publication without explicit signing and required configuration.
.DESCRIPTION
Checks the Gitea release workflow and Azure Artifact Signing environment variables before
building or publishing. This is configuration validation, not proof of Azure access or a
valid signature.
#>
[CmdletBinding()]
param(
   [string]$WorkflowPath = (Join-Path $PSScriptRoot '../../.gitea/workflows/release.yaml'),
   [switch]$RequireClientSecret
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$workflow = Get-Content -LiteralPath $WorkflowPath -Raw
foreach($requiredRef in @('AZURE_CLIENT_ID:', 'AZURE_TENANT_ID:', 'AZURE_CLIENT_SECRET:', 'ARTIFACT_SIGNING_ENDPOINT:', 'ARTIFACT_SIGNING_ACCOUNT:', 'ARTIFACT_SIGNING_PROFILE:', 'ARTIFACT_SIGNING_SUBJECT:'))
{
   if($workflow -notmatch "(?m)^[ \t]+$([regex]::Escape($requiredRef))")
   {
      throw "Release workflow is missing signing configuration wiring for '$requiredRef'. See docs/release-signing.md."
   }
}
if($workflow -notmatch '(?m)Release\.ps1')
{
   throw 'Release workflow must invoke the signed release script (.gitea/scripts/Release.ps1). See docs/release-signing.md.'
}
$guidVariables = @('AZURE_CLIENT_ID', 'AZURE_TENANT_ID')
$requiredVariables = @($guidVariables) + @('ARTIFACT_SIGNING_ENDPOINT', 'ARTIFACT_SIGNING_ACCOUNT', 'ARTIFACT_SIGNING_PROFILE', 'ARTIFACT_SIGNING_SUBJECT')
if($RequireClientSecret)
{
   $requiredVariables += 'AZURE_CLIENT_SECRET'
}
foreach($name in $requiredVariables)
{
   $value = [Environment]::GetEnvironmentVariable($name)
   if([string]::IsNullOrWhiteSpace($value)) { throw "Missing verified signing variable: $name" }
   if($name -in $guidVariables)
   {
      $identifier = [guid]::Empty
      if(-not [guid]::TryParseExact($value, 'D', [ref]$identifier) -or $identifier -eq [guid]::Empty) { throw "Invalid signing identifier: $name" }
   }
}
$endpoint = $null
if(-not [uri]::TryCreate($env:ARTIFACT_SIGNING_ENDPOINT, [UriKind]::Absolute, [ref]$endpoint) -or $endpoint.Scheme -ne 'https' -or -not $endpoint.Host.EndsWith('.codesigning.azure.net', [StringComparison]::OrdinalIgnoreCase))
{
   throw 'The verified Artifact Signing endpoint must use HTTPS on codesigning.azure.net.'
}
Write-Output 'Windows release signing configuration is present; Azure access and final signatures still require verification.'

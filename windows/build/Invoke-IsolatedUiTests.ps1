# Copyright (c) 2026 James Maes
# SPDX-License-Identifier: MIT
<#
.SYNOPSIS
Runs the built desktop tests on a new, non-interactive Win32 desktop.
#>
[CmdletBinding()]
param([string]$Filter)

$ErrorActionPreference = 'Stop'
if (-not $IsWindows) { throw 'WinUI tests require Windows.' }
if (-not ('PerfectCupTestRunner' -as [type]))
{
   Add-Type -TypeDefinition @'
using System;
using System.ComponentModel;
using System.Runtime.InteropServices;

public static class PerfectCupTestRunner
{
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct StartupInfo
    {
        public int Size;
        public string Reserved, Desktop, Title;
        public int X, Y, Width, Height, Columns, Rows, Fill, Flags;
        public short Show, ReservedSize;
        public IntPtr ReservedBytes, Input, Output, Error;
    }
    [StructLayout(LayoutKind.Sequential)]
    private struct ProcessInfo { public IntPtr Process, Thread; public int ProcessId, ThreadId; }

    [DllImport("user32", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateDesktop(string name, IntPtr device, IntPtr mode, uint flags, uint access, IntPtr security);
    [DllImport("user32")] private static extern bool CloseDesktop(IntPtr desktop);
    [DllImport("kernel32", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool CreateProcess(string exe, string command, IntPtr process, IntPtr thread, bool inherit,
        uint flags, IntPtr environment, string cwd, ref StartupInfo info, out ProcessInfo child);
    [DllImport("kernel32")] private static extern uint WaitForSingleObject(IntPtr process, uint timeout);
    [DllImport("kernel32")] private static extern bool GetExitCodeProcess(IntPtr process, out int exit);
    [DllImport("kernel32")] private static extern bool CloseHandle(IntPtr handle);

    public static int Run(string name, string exe, string command, string cwd)
    {
        // Omit DESKTOP_SWITCHDESKTOP. Never activate the desktop.
        var desktop = CreateDesktop(name, IntPtr.Zero, IntPtr.Zero, 0, 0x00ff, IntPtr.Zero);
        if (desktop == IntPtr.Zero) throw new Win32Exception();
        try
        {
            var info = new StartupInfo { Size = Marshal.SizeOf<StartupInfo>(), Desktop = @"WinSta0\" + name };
            if (!CreateProcess(exe, command, IntPtr.Zero, IntPtr.Zero, false, 0x08000000,
                IntPtr.Zero, cwd, ref info, out var child)) throw new Win32Exception();
            try
            {
                if (WaitForSingleObject(child.Process, uint.MaxValue) != 0 ||
                    !GetExitCodeProcess(child.Process, out int code)) throw new Win32Exception();
                return code;
            }
            finally { CloseHandle(child.Thread); CloseHandle(child.Process); }
        }
        finally { CloseDesktop(desktop); }
    }
}
'@
}
$desktop = 'PerfectCupTests-' + [guid]::NewGuid().ToString('N')
$log = Join-Path ([IO.Path]::GetTempPath()) "$desktop.log"
$runner = @'
$testArgs = @('test', 'tests/PerfectCup.Windows.UiTests', '--no-build')
if ($env:PERFECTCUP_TEST_FILTER) { $testArgs += @('--filter', $env:PERFECTCUP_TEST_FILTER) }
dotnet @testArgs *> $env:PERFECTCUP_TEST_LOG
exit $LASTEXITCODE
'@
$exe = Join-Path $PSHOME 'pwsh.exe'
$encoded = [Convert]::ToBase64String([Text.Encoding]::Unicode.GetBytes($runner))
$previous = $env:PERFECTCUP_TEST_DESKTOP, $env:PERFECTCUP_TEST_LOG, $env:PERFECTCUP_TEST_FILTER
try
{
   $env:PERFECTCUP_TEST_DESKTOP = $desktop
   $env:PERFECTCUP_TEST_LOG = $log
   $env:PERFECTCUP_TEST_FILTER = $Filter
   $result = [PerfectCupTestRunner]::Run($desktop, $exe, "pwsh -NoProfile -NonInteractive -EncodedCommand $encoded", (Split-Path $PSScriptRoot))
   Get-Content -LiteralPath $log
   if ($result -ne 0 -or (Get-Content -LiteralPath $log -Raw) -notmatch 'Passed:\s+[1-9]')
   {
      throw "Isolated UI tests failed or no tests passed. See $log"
   }
}
finally
{
   $env:PERFECTCUP_TEST_DESKTOP, $env:PERFECTCUP_TEST_LOG, $env:PERFECTCUP_TEST_FILTER = $previous
}

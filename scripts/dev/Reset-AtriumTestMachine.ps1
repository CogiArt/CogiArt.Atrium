# Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only
#
# Removes everything an elevated Atrium test run may have created on a DISPOSABLE test machine (CI runner): the services
# AtriumPostgres and AtriumSpeech, the "Installed apps" entry Atrium, the scheduled task folder \Atrium\, the event log source Atrium,
# the URL scheme atrium-keyhelper, and the given data and program roots. Never touches a service, folder or key whose name starts
# with Klacks. Refuses to run unless ATRIUM_IT=1 and, by default, unless it runs on a GitHub Actions runner (-AllowLocal overrides
# that, for PC 1 manual reproduction only).
#
# Example: pwsh scripts/dev/Reset-AtriumTestMachine.ps1 -DataRoot $env:ATRIUM_IT_ROOT -ProgramRoot "$env:ATRIUM_IT_ROOT-program"

#Requires -Version 7

[CmdletBinding()]
param(
    [string]$DataRoot = (Join-Path $env:ProgramData 'Atrium'),
    [string]$ProgramRoot = (Join-Path $env:ProgramFiles 'Atrium'),
    [switch]$AllowLocal
)

$ErrorActionPreference = 'Continue'

if ($env:ATRIUM_IT -ne '1') { throw 'Refused: set ATRIUM_IT=1 to confirm this is a disposable test machine.' }
if (-not $AllowLocal -and $env:GITHUB_ACTIONS -ne 'true') { throw 'Refused: runs only on a GitHub Actions runner unless -AllowLocal is given.' }

$services = @('AtriumPostgres', 'AtriumSpeech')
foreach ($name in $services) {
    if ($name -like 'Klacks*') { continue }
    if (Get-Service -Name $name -ErrorAction SilentlyContinue) {
        Stop-Service -Name $name -Force -ErrorAction SilentlyContinue
        & sc.exe delete $name | Out-Null
        "service $name deleted"
    }
}

$arp = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Atrium'
if (Test-Path -LiteralPath $arp) { Remove-Item -LiteralPath $arp -Recurse -Force; 'ARP entry removed' }

$scheme = 'HKLM:\SOFTWARE\Classes\atrium-keyhelper'
if (Test-Path -LiteralPath $scheme) { Remove-Item -LiteralPath $scheme -Recurse -Force; 'URL scheme removed' }

$tasks = Get-ScheduledTask -TaskPath '\Atrium\' -ErrorAction SilentlyContinue
foreach ($task in $tasks) { Unregister-ScheduledTask -TaskName $task.TaskName -TaskPath $task.TaskPath -Confirm:$false; "task $($task.TaskName) removed" }

if ([Diagnostics.EventLog]::SourceExists('Atrium')) { [Diagnostics.EventLog]::DeleteEventSource('Atrium'); 'event source removed' }

foreach ($root in @($DataRoot, $ProgramRoot)) {
    if (-not $root -or (Split-Path -Leaf $root) -like 'Klacks*') { continue }
    if (Test-Path -LiteralPath $root) {
        & takeown.exe /F $root /R /D Y | Out-Null
        & icacls.exe $root /reset /T /C /Q | Out-Null
        Remove-Item -LiteralPath $root -Recurse -Force
        "$root removed"
    }
}

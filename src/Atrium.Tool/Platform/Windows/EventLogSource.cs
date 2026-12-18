// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Runtime.Versioning;
using Atrium.Tool.Constants;
using Microsoft.Win32;

namespace Atrium.Tool.Platform.Windows;

/// <summary>
/// Registers the event log source Atrium in the Application log, using the message file of the .NET Framework that every supported
/// Windows carries, so error entries show their text.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class EventLogSource : IEventLogSource
{
    private const string SourceKey = @"SYSTEM\CurrentControlSet\Services\EventLog\Application\" + AtriumNames.EventSource;
    private const string MessageFile = @"%SystemRoot%\Microsoft.NET\Framework64\v4.0.30319\EventLogMessages.dll";
    private const int ErrorWarningInformation = 7;

    public void EnsureRegistered()
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using var key = root.CreateSubKey(SourceKey, writable: true);
        key.SetValue("EventMessageFile", MessageFile, RegistryValueKind.ExpandString);
        key.SetValue("TypesSupported", ErrorWarningInformation, RegistryValueKind.DWord);
    }
}

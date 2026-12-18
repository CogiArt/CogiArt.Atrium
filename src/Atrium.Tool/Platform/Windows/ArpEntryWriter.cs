// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Runtime.Versioning;
using Atrium.Tool.Constants;
using Microsoft.Win32;

namespace Atrium.Tool.Platform.Windows;

/// <summary>
/// Writes the "Installed apps" entry Atrium (64-bit uninstall key, publisher as the apps, no modify, no repair, uninstall string
/// "atrium.exe remove") and removes it with the last app.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class ArpEntryWriter : IArpEntryWriter
{
    private const string UninstallKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\" + AtriumNames.ArpKey;
    private const int Enabled = 1;

    public void Write(ArpEntry entry)
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        using var key = root.CreateSubKey(UninstallKey, writable: true);
        key.SetValue("DisplayName", AtriumNames.ProductName, RegistryValueKind.String);
        key.SetValue("DisplayVersion", entry.DisplayVersion, RegistryValueKind.String);
        key.SetValue("Publisher", AtriumNames.Publisher, RegistryValueKind.String);
        key.SetValue("UninstallString", entry.UninstallString, RegistryValueKind.String);
        key.SetValue("InstallLocation", entry.InstallLocation, RegistryValueKind.String);
        key.SetValue("NoModify", Enabled, RegistryValueKind.DWord);
        key.SetValue("NoRepair", Enabled, RegistryValueKind.DWord);
    }

    public void Remove()
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        root.DeleteSubKeyTree(UninstallKey, throwOnMissingSubKey: false);
    }
}

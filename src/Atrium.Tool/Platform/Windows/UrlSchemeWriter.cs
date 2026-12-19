// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Runtime.Versioning;
using Atrium.Tool.Constants;
using Microsoft.Win32;

namespace Atrium.Tool.Platform.Windows;

/// <summary>
/// Registers the <c>atrium-keyhelper:</c> URL scheme for all users (64-bit <c>HKLM\SOFTWARE\Classes</c>). The command is the executable
/// alone, without a placeholder for the URL, so no part of a link ever reaches the program.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class UrlSchemeWriter : IUrlSchemeWriter
{
    private const string SchemeKey = @"SOFTWARE\Classes\" + AtriumNames.UrlScheme;
    private const string CommandKey = SchemeKey + @"\shell\open\command";
    private const string ProtocolValue = "URL Protocol";
    private const string Description = "URL:Atrium recovery key";

    public void Register(string keyHelperPath)
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        root.DeleteSubKeyTree(SchemeKey, throwOnMissingSubKey: false);
        using var scheme = root.CreateSubKey(SchemeKey, writable: true);
        scheme.SetValue(string.Empty, Description, RegistryValueKind.String);
        scheme.SetValue(ProtocolValue, string.Empty, RegistryValueKind.String);
        using var command = root.CreateSubKey(CommandKey, writable: true);
        command.SetValue(string.Empty, $"\"{keyHelperPath}\"", RegistryValueKind.String);
    }

    public void Remove()
    {
        using var root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        root.DeleteSubKeyTree(SchemeKey, throwOnMissingSubKey: false);
    }
}

// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Runtime.Versioning;
using System.Security.Principal;
using Atrium.Tool.Cli;
using Atrium.Tool.Constants;

namespace Atrium.Tool.Platform.Windows;

/// <summary>
/// Refuses a command that needs administrator rights when the process is not elevated (exit 1, nothing changed).
/// </summary>
[SupportedOSPlatform("windows")]
public static class Elevation
{
    public static bool IsElevated() => new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);

    public static void Require(string command)
    {
        if (!IsElevated())
        {
            throw new AtriumToolException(AtriumExitCode.Error, $"{command} needs administrator rights; nothing was changed.");
        }
    }
}

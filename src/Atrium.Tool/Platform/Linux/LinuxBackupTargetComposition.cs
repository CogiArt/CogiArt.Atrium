// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Runtime.Versioning;
using Atrium.Tool.Backup;
using Atrium.Tool.Constants;
using Atrium.Tool.Locking;
using Atrium.Tool.Logging;
using Atrium.Tool.Registry;
using Microsoft.Extensions.Logging;

namespace Atrium.Tool.Platform.Linux;

/// <summary>
/// Runs <c>atrium backup-target</c> on Debian/Ubuntu as root: sets or clears the optional second backup folder.
/// </summary>
[UnsupportedOSPlatform("windows")]
public static class LinuxBackupTargetComposition
{
    public static int Run(string? target, SecretRedactor redactor, TextWriter error)
    {
        using var host = LinuxHost.Open("atrium backup-target", redactor, error);
        new BackupTargetService(
            new LinuxProvisioningLock(host.Layout.LockFile),
            new RegistryStore(host.Layout.Root, host.Factory.CreateLogger<RegistryStore>()),
            host.Factory.CreateLogger<BackupTargetService>()).Set(target);
        return (int)AtriumExitCode.Ok;
    }
}

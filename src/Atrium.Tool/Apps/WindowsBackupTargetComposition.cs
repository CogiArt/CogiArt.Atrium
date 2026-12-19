// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Runtime.Versioning;
using Atrium.Tool.Backup;
using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Locking;
using Atrium.Tool.Logging;
using Atrium.Tool.Paths;
using Atrium.Tool.Platform.Windows;
using Atrium.Tool.Registry;
using Microsoft.Extensions.Logging;

namespace Atrium.Tool.Apps;

/// <summary>
/// Runs <c>atrium backup-target</c> on Windows with an administrator check first.
/// </summary>
[SupportedOSPlatform("windows")]
public static class WindowsBackupTargetComposition
{
    private const string CommandName = "atrium backup-target";

    /// <param name="target">The new second target, null to clear it.</param>
    /// <param name="redactor">Shared redactor of this run.</param>
    /// <param name="error">Standard error.</param>
    public static int Run(string? target, SecretRedactor redactor, TextWriter error)
    {
        Elevation.Require(CommandName);
        var layout = WindowsLayoutResolver.Current();
        using var log = new AtriumLog(redactor, [new TextWriterLogSink(error), new FileLogSink(layout.Logs)], TimeProvider.System);
        var factory = new AtriumLoggerFactory(log);
        new BackupTargetService(
            new WindowsProvisioningLock(WindowsLockProbe.MutexName, layout.LockFile),
            new RegistryStore(layout.Root, factory.CreateLogger<RegistryStore>()),
            factory.CreateLogger<BackupTargetService>()).Set(target);
        return (int)AtriumExitCode.Ok;
    }
}

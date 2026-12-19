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
/// Runs <c>atrium backup</c> on Windows with an administrator check first. The provisioning lock is only held while the registry is
/// read; the whole run holds the backup lock (mutex and file of its own).
/// </summary>
[SupportedOSPlatform("windows")]
public static class WindowsBackupComposition
{
    private const string CommandName = "atrium backup";

    /// <param name="options">Parsed command line.</param>
    /// <param name="redactor">Shared redactor of this run.</param>
    /// <param name="error">Standard error.</param>
    public static int Run(BackupOptions options, SecretRedactor redactor, TextWriter error)
    {
        Elevation.Require(CommandName);
        var layout = WindowsLayoutResolver.Current();
        using var log = new AtriumLog(redactor, [new TextWriterLogSink(error), new FileLogSink(layout.Logs)], TimeProvider.System);
        var factory = new AtriumLoggerFactory(log);
        var service = Create(layout, factory, redactor);
        try
        {
            service.RunAsync(options.Apps, options.Reason, CancellationToken.None).GetAwaiter().GetResult();
        }
        catch (Exception failure)
        {
            using var fileOnly = new AtriumLog(redactor, [new FileLogSink(layout.Logs)], TimeProvider.System);
            fileOnly.CreateLogger(typeof(BackupService).FullName!).LogError(failure, "atrium backup failed: {Message}", failure.Message);
            throw;
        }

        return (int)AtriumExitCode.Ok;
    }

    public static BackupService Create(AtriumLayout layout, ILoggerFactory factory, SecretRedactor redactor)
    {
        var acl = new WindowsAclWriter();
        var protector = new DpapiMachineProtector();
        return new BackupService(
            layout,
            new WindowsProvisioningLock(WindowsLockProbe.MutexName, layout.LockFile),
            new WindowsProvisioningLock(AtriumNames.BackupMutex, layout.BackupLockFile),
            new RegistryStore(layout.Root, factory.CreateLogger<RegistryStore>()),
            new PgDumpSnapshot(layout, new ToolProcess(factory.CreateLogger<ToolProcess>()), redactor),
            new MachineKeyStore(layout, protector, acl),
            new AppKeyStore(layout, protector, acl),
            acl,
            TimeProvider.System,
            factory.CreateLogger<BackupService>(),
            new SecondTargetCopier(factory.CreateLogger<SecondTargetCopier>()));
    }
}

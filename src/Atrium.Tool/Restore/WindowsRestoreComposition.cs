// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Runtime.Versioning;
using Atrium.Tool.Apps;
using Atrium.Tool.Backup;
using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Locking;
using Atrium.Tool.Logging;
using Atrium.Tool.Paths;
using Atrium.Tool.Platform.Windows;
using Atrium.Tool.Postgres;
using Atrium.Tool.Registry;
using Microsoft.Extensions.Logging;

namespace Atrium.Tool.Restore;

/// <summary>
/// Runs <c>atrium restore</c> on Windows with an administrator check first. The recovery key, when asked for, is read before the
/// service starts, so a mistyped key stops the run before anything is touched.
/// </summary>
[SupportedOSPlatform("windows")]
public static class WindowsRestoreComposition
{
    private const string CommandName = "atrium restore";

    /// <param name="options">Parsed command line.</param>
    /// <param name="redactor">Shared redactor of this run.</param>
    /// <param name="error">Standard error.</param>
    public static int Run(RestoreOptions options, SecretRedactor redactor, TextWriter error)
    {
        Elevation.Require(CommandName);
        var layout = WindowsLayoutResolver.Current();
        using var log = new AtriumLog(redactor, [new TextWriterLogSink(error), new FileLogSink(layout.Logs)], TimeProvider.System);
        var factory = new AtriumLoggerFactory(log);
        var acl = new WindowsAclWriter();
        var machineKeys = new MachineKeyStore(layout, new DpapiMachineProtector(), acl);
        try
        {
            using var recovery = options.RecoveryKeyPrompt ? RecoveryKeyPrompt.Read(Console.In, Console.Error, !Console.IsInputRedirected) : null;
            new RestoreService(
                layout,
                new WindowsProvisioningLock(WindowsLockProbe.MutexName, layout.LockFile),
                new WindowsProvisioningLock(AtriumNames.BackupMutex, layout.BackupLockFile),
                new RegistryStore(layout.Root, factory.CreateLogger<RegistryStore>()),
                acl,
                new BackupOpener(machineKeys),
                (port, password, database) => new NpgsqlPostgresAdmin(port, password, database),
                new PgRestorer(new ToolProcess(factory.CreateLogger<ToolProcess>())),
                redactor,
                TimeProvider.System,
                factory.CreateLogger<RestoreService>()).RunAsync(options, recovery, CancellationToken.None).GetAwaiter().GetResult();
        }
        catch (Exception failure)
        {
            using var fileOnly = new AtriumLog(redactor, [new FileLogSink(layout.Logs)], TimeProvider.System);
            fileOnly.CreateLogger(typeof(RestoreService).FullName!).LogError(failure, "atrium restore failed: {Message}", failure.Message);
            throw;
        }

        return (int)AtriumExitCode.Ok;
    }
}

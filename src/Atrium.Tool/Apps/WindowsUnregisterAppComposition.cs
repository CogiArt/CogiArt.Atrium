// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Backup;
using System.Runtime.Versioning;
using Atrium.Tool.Constants;
using Atrium.Tool.Ensure;
using Atrium.Tool.Locking;
using Atrium.Tool.Logging;
using Atrium.Tool.Paths;
using Atrium.Tool.Platform.Windows;
using Atrium.Tool.Postgres;
using Atrium.Tool.Registry;
using Microsoft.Extensions.Logging;

namespace Atrium.Tool.Apps;

/// <summary>
/// Builds the real unregister-app on Windows and runs it with an administrator check first (exit 1 without elevation). A failure is
/// also written to the dated log file before it reaches the entry point, which reports it on standard error.
/// </summary>
[SupportedOSPlatform("windows")]
public static class WindowsUnregisterAppComposition
{
    private const string CommandName = "atrium unregister-app";

    /// <param name="app">App to unregister.</param>
    /// <param name="deleteData">Drop its databases and role instead of keeping them.</param>
    /// <param name="redactor">Shared redactor of this run.</param>
    /// <param name="error">Standard error.</param>
    public static int Run(AppId app, bool deleteData, SecretRedactor redactor, TextWriter error)
    {
        Elevation.Require(CommandName);

        var layout = WindowsLayoutResolver.Current();
        using var log = new AtriumLog(redactor, [new TextWriterLogSink(error), new FileLogSink(layout.Logs)], TimeProvider.System);
        var factory = new AtriumLoggerFactory(log);
        var service = new UnregisterAppService(
            layout,
            new WindowsProvisioningLock(WindowsLockProbe.MutexName, layout.LockFile),
            new RegistryStore(layout.Root, factory.CreateLogger<RegistryStore>()),
            (port, password) => new NpgsqlPostgresAdmin(port, password),
            new WindowsKeyPerFileSecretsWriter(layout, new WindowsAclWriter()),
            new WindowsAclWriter(),
            WindowsRemoveComposition.Build(layout, factory, Console.Out),
            redactor,
            TimeProvider.System,
            factory.CreateLogger<UnregisterAppService>(),
            (registry, id, token) => WindowsBackupComposition.Create(layout, factory, redactor)
                .RunWithRegistryAsync(registry, [id], BackupReasons.PreDelete, token));
        try
        {
            service.RunAsync(app, deleteData, CancellationToken.None).GetAwaiter().GetResult();
        }
        catch (Exception failure)
        {
            using var fileOnly = new AtriumLog(redactor, [new FileLogSink(layout.Logs)], TimeProvider.System);
            fileOnly.CreateLogger(typeof(UnregisterAppService).FullName!).LogError(failure, "atrium unregister-app failed: {Message}", failure.Message);
            throw;
        }

        return (int)AtriumExitCode.Ok;
    }
}

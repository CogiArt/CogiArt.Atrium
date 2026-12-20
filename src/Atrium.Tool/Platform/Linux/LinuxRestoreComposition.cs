// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Runtime.Versioning;
using Atrium.Tool.Apps;
using Atrium.Tool.Backup;
using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Locking;
using Atrium.Tool.Logging;
using Atrium.Tool.Paths;
using Atrium.Tool.Platform.Linux;
using Atrium.Tool.Processes;
using Atrium.Tool.Registry;
using Atrium.Tool.Restore;
using Microsoft.Extensions.Logging;

namespace Atrium.Tool.Platform.Linux;

/// <summary>
/// Runs <c>atrium restore</c> on Debian/Ubuntu as root: the dump is loaded as postgres over the socket (peer authentication), the
/// backup is opened with the machine key or the recovery key.
/// </summary>
[UnsupportedOSPlatform("windows")]
public static class LinuxRestoreComposition
{
    private const string ReloadSql = "SELECT pg_catalog.pg_reload_conf()";

    public static int Run(RestoreOptions options, SecretRedactor redactor, TextWriter error)
    {
        using var host = LinuxHost.Open("atrium restore", redactor, error);
        using var recovery = options.RecoveryKeyPrompt ? RecoveryKeyPrompt.Read(Console.In, Console.Error, !Console.IsInputRedirected) : null;
        Create(host.Layout, host.Factory, redactor).RunAsync(options, recovery, CancellationToken.None).GetAwaiter().GetResult();
        return (int)AtriumExitCode.Ok;
    }

    public static RestoreService Create(AtriumLayout layout, ILoggerFactory factory, SecretRedactor redactor)
    {
        var acl = new UnixAclWriter();
        var runner = new ProcessRunner(factory.CreateLogger<ProcessRunner>());
        var provisioner = new LinuxClusterProvisioner(layout, runner, new SystemdManager(runner, SystemdManager.ProductionUnitFolder), TimeProvider.System, factory.CreateLogger<LinuxClusterProvisioner>());
        return new RestoreService(
            layout,
            new LinuxProvisioningLock(layout.LockFile),
            new LinuxProvisioningLock(layout.BackupLockFile),
            new RegistryStore(layout.Root, factory.CreateLogger<RegistryStore>()),
            acl,
            new BackupOpener(new MachineKeyStore(layout, new FileModeProtector(), acl)),
            (port, _, database) => new SocketPostgresAdmin(port, database),
            new PgRestorer(new ToolProcess(factory.CreateLogger<ToolProcess>()), overSocketAsPostgres: true),
            redactor,
            TimeProvider.System,
            factory.CreateLogger<RestoreService>(),
            RestoreMode.Linux(async (registry, restoreDb, superuser, token) =>
            {
                provisioner.WriteAccessFiles(registry.Apps.Select(entry => (entry.ServiceAccount, entry.Role, entry.Database)).ToList(), restoreDb);
                await superuser.ExecuteAsync(ReloadSql, token).ConfigureAwait(false);
            }));
    }
}

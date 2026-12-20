// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Reflection;
using System.Runtime.Versioning;
using Atrium.Tool.Backup;
using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Ensure;
using Atrium.Tool.Locking;
using Atrium.Tool.Logging;
using Atrium.Tool.Paths;
using Atrium.Tool.Platform.Linux;
using Atrium.Tool.Ports;
using Atrium.Tool.Processes;
using Atrium.Tool.Registry;
using Microsoft.Extensions.Logging;

namespace Atrium.Tool.Apps;

/// <summary>
/// Runs <c>atrium ensure</c> on Debian/Ubuntu: refuses to run unless root, builds the Linux services on the real system and runs them.
/// </summary>
[UnsupportedOSPlatform("windows")]
public static class LinuxEnsureComposition
{
    private const string VersionSeparator = "+";
    private const string FallbackVersion = AtriumDefaults.UnknownVersion;

    public static int Run(SecretRedactor redactor, TextWriter error)
    {
        if (!Environment.IsPrivilegedProcess)
        {
            throw new AtriumToolException(AtriumExitCode.Error, "atrium ensure needs root; nothing was changed.");
        }

        var layout = LinuxAtriumLayout.Production();
        Directory.CreateDirectory(layout.Logs);
        using var log = new AtriumLog(redactor, [new TextWriterLogSink(error), new FileLogSink(layout.Logs)], TimeProvider.System);
        var factory = new AtriumLoggerFactory(log);
        var runner = new ProcessRunner(factory.CreateLogger<ProcessRunner>());
        var systemd = new SystemdManager(runner, SystemdManager.ProductionUnitFolder);
        var service = new LinuxEnsureService(
            layout,
            ToolVersion(),
            new LinuxClusterProvisioner(layout, runner, systemd, TimeProvider.System, factory.CreateLogger<LinuxClusterProvisioner>()),
            systemd,
            port => new SocketPostgresAdmin(port),
            new LinuxProvisioningLock(layout.LockFile),
            new RegistryStore(layout.Root, factory.CreateLogger<RegistryStore>()),
            new TcpPortProbe(),
            Path.Combine(layout.ProgramBase, AtriumNames.ToolExecutable),
            factory.CreateLogger<LinuxEnsureService>());
        service.RunAsync(CancellationToken.None).GetAwaiter().GetResult();
        return (int)AtriumExitCode.Ok;
    }

    public static int RegisterApp(RegisterAppOptions options, SecretRedactor redactor, TextWriter error)
    {
        if (!Environment.IsPrivilegedProcess)
        {
            throw new AtriumToolException(AtriumExitCode.Error, "atrium register-app needs root; nothing was changed.");
        }

        var layout = LinuxAtriumLayout.Production();
        using var log = new AtriumLog(redactor, [new TextWriterLogSink(error), new FileLogSink(layout.Logs)], TimeProvider.System);
        var factory = new AtriumLoggerFactory(log);
        var runner = new ProcessRunner(factory.CreateLogger<ProcessRunner>());
        var systemd = new SystemdManager(runner, SystemdManager.ProductionUnitFolder);
        new LinuxRegisterAppService(
            new LinuxProvisioningLock(layout.LockFile),
            new RegistryStore(layout.Root, factory.CreateLogger<RegistryStore>()),
            layout,
            port => new SocketPostgresAdmin(port),
            new LinuxClusterProvisioner(layout, runner, systemd, TimeProvider.System, factory.CreateLogger<LinuxClusterProvisioner>()),
            runner,
            TimeProvider.System,
            factory.CreateLogger<LinuxRegisterAppService>())
            .RunAsync(options.App, options.ServiceAccount, options.ServiceName, options.SecretsOut, CancellationToken.None).GetAwaiter().GetResult();
        return (int)AtriumExitCode.Ok;
    }

    public static int UnregisterApp(AppId app, bool deleteData, SecretRedactor redactor, TextWriter error)
    {
        if (!Environment.IsPrivilegedProcess)
        {
            throw new AtriumToolException(AtriumExitCode.Error, "atrium unregister-app needs root; nothing was changed.");
        }

        var layout = LinuxAtriumLayout.Production();
        using var log = new AtriumLog(redactor, [new TextWriterLogSink(error), new FileLogSink(layout.Logs)], TimeProvider.System);
        var factory = new AtriumLoggerFactory(log);
        var runner = new ProcessRunner(factory.CreateLogger<ProcessRunner>());
        var systemd = new SystemdManager(runner, SystemdManager.ProductionUnitFolder);
        new LinuxUnregisterAppService(
            new LinuxProvisioningLock(layout.LockFile),
            new RegistryStore(layout.Root, factory.CreateLogger<RegistryStore>()),
            port => new SocketPostgresAdmin(port),
            new LinuxClusterProvisioner(layout, runner, systemd, TimeProvider.System, factory.CreateLogger<LinuxClusterProvisioner>()),
            TimeProvider.System,
            factory.CreateLogger<LinuxUnregisterAppService>(),
            (registry, id, token) => LinuxBackupComposition.Create(layout, factory, redactor).RunWithRegistryAsync(registry, [id], BackupReasons.PreDelete, token))
            .RunAsync(app, deleteData, CancellationToken.None).GetAwaiter().GetResult();
        return (int)AtriumExitCode.Ok;
    }

    private static string ToolVersion()
    {
        var text = typeof(LinuxEnsureComposition).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? FallbackVersion;
        return text.Split(VersionSeparator)[0];
    }
}

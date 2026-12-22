// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Runtime.Versioning;
using Atrium.Tool.Apps;
using Atrium.Tool.Constants;
using Atrium.Tool.Locking;
using Atrium.Tool.Logging;
using Atrium.Tool.Processes;
using Atrium.Tool.Registry;
using Atrium.Tool.Secrets;
using Microsoft.Extensions.Logging;

namespace Atrium.Tool.Platform.Docker;

/// <summary>
/// Runs <c>atrium register-app</c> inside the Docker image: the provisioning job's volumes, the <c>atrium-admin</c> secret and the
/// app's secrets volume.
/// </summary>
[UnsupportedOSPlatform("windows")]
public static class DockerRegisterAppComposition
{
    public static int Run(RegisterAppOptions options, SecretRedactor redactor, TextWriter error)
    {
        var layout = DockerAtriumLayout.Production();
        using var log = new AtriumLog(redactor, [new TextWriterLogSink(error)], TimeProvider.System);
        using var factory = new AtriumLoggerFactory(log);
        var adminPassword = SecretFile.Read(DockerSettings.AdminPasswordFile);
        redactor.Register(adminPassword);
        Directory.CreateDirectory(layout.Admin);
        new DockerRegisterAppService(
            layout,
            new LinuxProvisioningLock(layout.LockFile),
            new RegistryStore(layout.Root, factory.CreateLogger<RegistryStore>()),
            port => new TcpPostgresAdmin(DockerSettings.PostgresHost, port, adminPassword),
            new DockerSecretsWriter(
                layout,
                new UnixPermissions(new ProcessRunner(factory.CreateLogger<ProcessRunner>())),
                new ProcMountTable(DockerSettings.MountInfoFile),
                DockerSettings.AdminPasswordFile),
            DockerSettings.PostgresHost,
            redactor,
            TimeProvider.System,
            factory.CreateLogger<DockerRegisterAppService>()).RunAsync(options, CancellationToken.None).GetAwaiter().GetResult();
        return (int)AtriumExitCode.Ok;
    }
}

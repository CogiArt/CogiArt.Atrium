// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Reflection;
using System.Runtime.Versioning;
using Atrium.Tool.Constants;
using Atrium.Tool.Locking;
using Atrium.Tool.Logging;
using Atrium.Tool.Registry;
using Atrium.Tool.Secrets;
using Microsoft.Extensions.Logging;

namespace Atrium.Tool.Platform.Docker;

/// <summary>
/// Runs <c>atrium ensure</c> inside the Docker image (the provisioning job): builds the services on the mounted volumes and the
/// <c>atrium-admin</c> secret and runs them.
/// </summary>
[UnsupportedOSPlatform("windows")]
public static class DockerEnsureComposition
{
    private const string VersionSeparator = "+";

    public static int Run(SecretRedactor redactor, TextWriter error)
    {
        var layout = DockerAtriumLayout.Production();
        Directory.CreateDirectory(layout.Admin);
        using var log = new AtriumLog(redactor, [new TextWriterLogSink(error)], TimeProvider.System);
        using var factory = new AtriumLoggerFactory(log);
        var password = SecretFile.Read(DockerSettings.AdminPasswordFile);
        redactor.Register(password);
        Directory.CreateDirectory(layout.Root);
        new DockerEnsureService(
            layout,
            ToolVersion(),
            () => new TcpPostgresAdmin(DockerSettings.PostgresHost, DockerSettings.DefaultPostgresPort, password),
            new LinuxProvisioningLock(layout.LockFile),
            new RegistryStore(layout.Root, factory.CreateLogger<RegistryStore>()),
            DockerSettings.DefaultPostgresPort,
            redactor,
            factory.CreateLogger<DockerEnsureService>()).RunAsync(CancellationToken.None).GetAwaiter().GetResult();
        return (int)AtriumExitCode.Ok;
    }

    private static string ToolVersion()
    {
        var text = typeof(DockerEnsureComposition).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? AtriumDefaults.UnknownVersion;
        return text.Split(VersionSeparator)[0];
    }
}

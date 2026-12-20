// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Runtime.Versioning;
using Atrium.Tool.Apps;
using Atrium.Tool.Constants;
using Atrium.Tool.Locking;
using Atrium.Tool.Logging;
using Atrium.Tool.Registry;
using Microsoft.Extensions.Logging;

namespace Atrium.Tool.Platform.Linux;

/// <summary>
/// Runs <c>atrium register-app</c> on Debian/Ubuntu as root.
/// </summary>
[UnsupportedOSPlatform("windows")]
public static class LinuxRegisterAppComposition
{
    public static int Run(RegisterAppOptions options, SecretRedactor redactor, TextWriter error)
    {
        using var host = LinuxHost.Open("atrium register-app", redactor, error);
        new LinuxRegisterAppService(
            new LinuxProvisioningLock(host.Layout.LockFile),
            new RegistryStore(host.Layout.Root, host.Factory.CreateLogger<RegistryStore>()),
            host.Layout,
            port => new SocketPostgresAdmin(port),
            host.Provisioner,
            host.Runner,
            host.Redactor,
            TimeProvider.System,
            host.Factory.CreateLogger<LinuxRegisterAppService>())
            .RunAsync(
                new LinuxRegisterAppRequest(options.App, options.ServiceAccount, options.ServiceName, options.SecretsOut, options.KeyringDir, options.AppVersion, options.AtriumMinVersion, options.Database),
                CancellationToken.None).GetAwaiter().GetResult();
        return (int)AtriumExitCode.Ok;
    }
}

// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Runtime.Versioning;
using Atrium.Tool.Constants;
using Atrium.Tool.Locking;
using Atrium.Tool.Logging;
using Atrium.Tool.Registry;
using Microsoft.Extensions.Logging;

namespace Atrium.Tool.Platform.Linux;

/// <summary>
/// Runs <c>atrium remove</c> on Debian/Ubuntu as root.
/// </summary>
[UnsupportedOSPlatform("windows")]
public static class LinuxRemoveComposition
{
    public static int Run(bool deleteData, SecretRedactor redactor, TextWriter error)
    {
        using var host = LinuxHost.Open("atrium remove", redactor, error);
        Create(host, Console.Out).Run(deleteData);
        return (int)AtriumExitCode.Ok;
    }

    public static LinuxRemoveService Create(LinuxHost host, TextWriter output) => new(
        host.Layout,
        new LinuxProvisioningLock(host.Layout.LockFile),
        new RegistryStore(host.Layout.Root, host.Factory.CreateLogger<RegistryStore>()),
        host.Systemd,
        host.Runner,
        output,
        host.Factory.CreateLogger<LinuxRemoveService>());
}

// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Runtime.Versioning;
using Atrium.Tool.Apps;
using Atrium.Tool.Backup;
using Atrium.Tool.Constants;
using Atrium.Tool.Locking;
using Atrium.Tool.Logging;
using Atrium.Tool.Registry;
using Atrium.Tool.Speech;
using Microsoft.Extensions.Logging;

namespace Atrium.Tool.Platform.Linux;

/// <summary>
/// Runs <c>atrium unregister-app</c> on Debian/Ubuntu as root, with a last backup before data is deleted.
/// </summary>
[UnsupportedOSPlatform("windows")]
public static class LinuxUnregisterAppComposition
{
    public static int Run(AppId app, bool deleteData, SecretRedactor redactor, TextWriter error)
    {
        using var host = LinuxHost.Open("atrium unregister-app", redactor, error);
        new LinuxUnregisterAppService(
            new LinuxProvisioningLock(host.Layout.LockFile),
            new RegistryStore(host.Layout.Root, host.Factory.CreateLogger<RegistryStore>()),
            port => new SocketPostgresAdmin(port),
            host.Provisioner,
            new SpeechClientFile(host.Layout, new SpeechUnixAclWriter(host.Runner)),
            TimeProvider.System,
            host.Factory.CreateLogger<LinuxUnregisterAppService>(),
            (registry, id, token) => LinuxBackupComposition.Create(host.Layout, host.Factory, redactor).RunWithRegistryAsync(registry, [id], BackupReasons.PreDelete, token))
            .RunAsync(app, deleteData, CancellationToken.None).GetAwaiter().GetResult();
        return (int)AtriumExitCode.Ok;
    }
}

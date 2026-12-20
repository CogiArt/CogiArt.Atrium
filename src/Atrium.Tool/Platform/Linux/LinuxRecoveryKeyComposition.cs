// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Runtime.Versioning;
using Atrium.Tool.Apps;
using Atrium.Tool.Backup;
using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Locking;
using Atrium.Tool.Logging;
using Atrium.Tool.Paths;
using Atrium.Tool.Registry;
using Microsoft.Extensions.Logging;

namespace Atrium.Tool.Platform.Linux;

/// <summary>
/// Runs <c>atrium rotate-recovery-key</c> on Debian/Ubuntu as root, on a console only: the key is shown once and its last group is
/// typed back to confirm it.
/// </summary>
[UnsupportedOSPlatform("windows")]
public static class LinuxRecoveryKeyComposition
{
    public static int Run(SecretRedactor redactor, TextWriter error)
    {
        if (Console.IsInputRedirected || Console.IsOutputRedirected)
        {
            throw new AtriumToolException(
                AtriumExitCode.Error,
                "The recovery key is shown only on a console where you type: start atrium rotate-recovery-key in a terminal, not with redirected input or output.");
        }

        using var host = LinuxHost.Open("atrium rotate-recovery-key", redactor, error);
        return Run(host, Console.In, Console.Out);
    }

    public static int Run(LinuxHost host, TextReader input, TextWriter output)
    {
        var layout = host.Layout;
        new RecoveryKeyService(
            layout,
            new LinuxProvisioningLock(layout.LockFile),
            new LinuxProvisioningLock(layout.BackupLockFile),
            new RegistryStore(layout.Root, host.Factory.CreateLogger<RegistryStore>()),
            new MachineKeyStore(layout, new FileModeProtector(), new UnixAclWriter()),
            host.Redactor,
            host.Factory.CreateLogger<RecoveryKeyService>()).CreateOrRotate(input, output);
        return (int)AtriumExitCode.Ok;
    }
}

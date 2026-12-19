// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Runtime.Versioning;
using Atrium.Tool.Backup;
using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Locking;
using Atrium.Tool.Logging;
using Atrium.Tool.Paths;
using Atrium.Tool.Platform.Windows;
using Atrium.Tool.Registry;
using Microsoft.Extensions.Logging;

namespace Atrium.Tool.Apps;

/// <summary>
/// Runs <c>atrium rotate-recovery-key</c> on Windows with an administrator check first. The key is written to standard output only; the
/// log never receives it.
/// </summary>
[SupportedOSPlatform("windows")]
public static class WindowsRecoveryKeyComposition
{
    private const string CommandName = "atrium rotate-recovery-key";

    /// <param name="redactor">Shared redactor of this run.</param>
    /// <param name="error">Standard error.</param>
    public static int Run(SecretRedactor redactor, TextWriter error)
    {
        Elevation.Require(CommandName);
        RequireConsole();
        return Run(WindowsLayoutResolver.Current(), redactor, error, Console.In, Console.Out);
    }

    public static bool HasConsole() => WindowsLayoutResolver.IsCiTestRoot() || (!Console.IsInputRedirected && !Console.IsOutputRedirected);

    private static void RequireConsole()
    {
        if (!HasConsole())
        {
            throw new AtriumToolException(
                AtriumExitCode.Error,
                "The recovery key is shown only on a console where you type: start atrium rotate-recovery-key in an administrator terminal, not with redirected input or output.");
        }
    }

    /// <param name="layout">Folders of this installation.</param>
    /// <param name="redactor">Shared redactor of this run.</param>
    /// <param name="error">Standard error.</param>
    /// <param name="input">Where the confirmation is typed.</param>
    /// <param name="output">Where the key is shown.</param>
    public static int Run(AtriumLayout layout, SecretRedactor redactor, TextWriter error, TextReader input, TextWriter output)
    {
        using var log = new AtriumLog(redactor, [new TextWriterLogSink(error), new FileLogSink(layout.Logs)], TimeProvider.System);
        var factory = new AtriumLoggerFactory(log);
        var service = new RecoveryKeyService(
            layout,
            new WindowsProvisioningLock(WindowsLockProbe.MutexName, layout.LockFile),
            new WindowsProvisioningLock(AtriumNames.BackupMutex, layout.BackupLockFile),
            new RegistryStore(layout.Root, factory.CreateLogger<RegistryStore>()),
            new MachineKeyStore(layout, new DpapiMachineProtector(), new WindowsAclWriter()),
            redactor,
            factory.CreateLogger<RecoveryKeyService>());
        service.CreateOrRotate(input, output);
        return (int)AtriumExitCode.Ok;
    }
}

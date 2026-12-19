// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Runtime.Versioning;
using Atrium.Tool.Backup;
using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Locking;
using Atrium.Tool.Logging;
using Atrium.Tool.Paths;
using Atrium.Tool.Platform.Linux;
using Atrium.Tool.Registry;
using Microsoft.Extensions.Logging;

namespace Atrium.Tool.Apps;

/// <summary>
/// Runs <c>atrium backup</c> on Debian/Ubuntu as root: peer authentication as the backup role, no password. The keys are stored in
/// root-only files (<see cref="UnixAclWriter"/> keeps the folder 0700 and the files 0600), so the file-mode protector is allowed here.
/// </summary>
[UnsupportedOSPlatform("windows")]
public static class LinuxBackupComposition
{
    public static int Run(BackupOptions options, SecretRedactor redactor, TextWriter error)
    {
        if (!Environment.IsPrivilegedProcess)
        {
            throw new AtriumToolException(AtriumExitCode.Error, "atrium backup needs root; nothing was changed.");
        }

        var layout = LinuxAtriumLayout.Production();
        Directory.CreateDirectory(layout.Logs);
        using var log = new AtriumLog(redactor, [new TextWriterLogSink(error), new FileLogSink(layout.Logs)], TimeProvider.System);
        Create(layout, new AtriumLoggerFactory(log), redactor).RunAsync(options.Apps, options.Reason, CancellationToken.None).GetAwaiter().GetResult();
        return (int)AtriumExitCode.Ok;
    }

    public static BackupService Create(AtriumLayout layout, ILoggerFactory factory, SecretRedactor redactor)
    {
        var acl = new UnixAclWriter();
        var protector = new FileModeProtector();
        return new BackupService(
            layout,
            new LinuxProvisioningLock(layout.LockFile),
            new LinuxProvisioningLock(layout.BackupLockFile),
            new RegistryStore(layout.Root, factory.CreateLogger<RegistryStore>()),
            new PgDumpSnapshot(layout, new ToolProcess(factory.CreateLogger<ToolProcess>()), redactor, PgConnectionStyle.Linux),
            new MachineKeyStore(layout, protector, acl),
            new AppKeyStore(layout, protector, acl),
            acl,
            TimeProvider.System,
            factory.CreateLogger<BackupService>(),
            new SecondTargetCopier(factory.CreateLogger<SecondTargetCopier>()));
    }
}

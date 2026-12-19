// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Principal;
using Atrium.Tool.Cli;
using Atrium.Tool.Apps;
using Atrium.Tool.Constants;
using Atrium.Tool.Legacy;
using Atrium.Tool.Localization;
using Atrium.Tool.Locking;
using Atrium.Tool.Logging;
using Atrium.Tool.Paths;
using Atrium.Tool.Platform.Windows;
using Atrium.Tool.Ports;
using Atrium.Tool.Speech;
using Atrium.Tool.Postgres;
using Atrium.Tool.Processes;
using Atrium.Tool.Registry;
using Microsoft.Extensions.Logging;

namespace Atrium.Tool.Ensure;

/// <summary>
/// Builds the real ensure on Windows and runs it with an administrator check first (exit 1 without elevation), on the layout of
/// <see cref="WindowsLayoutResolver"/>. A failure is also written to the dated log file before it reaches the entry point, which
/// reports it on standard error.
/// </summary>
[SupportedOSPlatform("windows")]
public static class WindowsEnsureComposition
{
    private const string CommandName = "atrium ensure";

    public static int Run(EnsureOptions options, SecretRedactor redactor, TextWriter error)
    {
        Elevation.Require(CommandName);

        var layout = WindowsLayoutResolver.Current();
        using var log = new AtriumLog(redactor, [new TextWriterLogSink(error), new FileLogSink(layout.Logs)], TimeProvider.System);
        var services = new WindowsServiceManager();
        var acl = new WindowsAclWriter();
        var owner = new PortOwner(ListenerOwnerLookup.ListenerProcessIds, ImagePathOf, layout.ProgramBase);
        var platform = new EnsurePlatform(
            services,
            acl,
            new ArpEntryWriter(),
            new WindowsTaskScheduler(new ProcessRunner(Logger<ProcessRunner>(log)), Path.Combine(layout.Admin, "task-work")),
            new EventLogSource(),
            new LegacyDistillDetector(services.Exists, Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData)),
            new TcpPortProbe(),
            owner.Of,
            new HttpSpeechProbe(),
            new UrlSchemeWriter());
        var cluster = new ClusterInitializer(
            new ProcessRunner(Logger<ProcessRunner>(log)),
            acl,
            redactor,
            TimeProvider.System,
            Logger<ClusterInitializer>(log),
            WindowsIdentity.GetCurrent().User!.Value);
        var ensure = new EnsureService(
            layout,
            MachineRid(),
            platform,
            cluster,
            (port, password) => new NpgsqlPostgresAdmin(port, password),
            new WindowsProvisioningLock(WindowsLockProbe.MutexName, layout.LockFile),
            new RegistryStore(layout.Root, Logger<RegistryStore>(log)),
            DisplayNameTable.Load(),
            redactor,
            Console.Out,
            Logger<EnsureService>(log));
        try
        {
            ensure.RunAsync(options, CancellationToken.None).GetAwaiter().GetResult();
        }
        catch (Exception failure)
        {
            using var fileOnly = new AtriumLog(redactor, [new FileLogSink(layout.Logs)], TimeProvider.System);
            fileOnly.CreateLogger(typeof(EnsureService).FullName!).LogError(failure, "atrium ensure failed: {Message}", failure.Message);
            throw;
        }

        if (options.AskRecoveryKey && !WindowsRecoveryKeyComposition.HasConsole())
        {
            error.WriteLine("No console to show the recovery key on; it was not created. Run atrium rotate-recovery-key in an administrator terminal.");
        }
        else if (options.AskRecoveryKey && new RegistryStore(layout.Root, Logger<RegistryStore>(log)).Read() is { Backup.RecoveryKey.State: RecoveryKeyState.Missing })
        {
            WindowsRecoveryKeyComposition.Run(layout, redactor, error, Console.In, Console.Out);
        }

        return (int)AtriumExitCode.Ok;
    }

    internal static string? ImagePathOf(int pid)
    {
        try
        {
            using var process = Process.GetProcessById(pid);
            return process.MainModule?.FileName;
        }
        catch (Exception failure) when (failure is ArgumentException or InvalidOperationException or Win32Exception or NotSupportedException)
        {
            return null;
        }
    }

    private static ILogger<T> Logger<T>(AtriumLog log) => new AtriumLoggerFactory(log).CreateLogger<T>();

    private static string MachineRid() =>
        RuntimeInformation.OSArchitecture == Architecture.Arm64 ? AtriumNames.WindowsArm64Rid : AtriumNames.WindowsX64Rid;
}

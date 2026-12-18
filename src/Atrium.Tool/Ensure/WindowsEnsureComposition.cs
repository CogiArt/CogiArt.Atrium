// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Security.Principal;
using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Legacy;
using Atrium.Tool.Localization;
using Atrium.Tool.Locking;
using Atrium.Tool.Logging;
using Atrium.Tool.Paths;
using Atrium.Tool.Platform.Windows;
using Atrium.Tool.Ports;
using Atrium.Tool.Postgres;
using Atrium.Tool.Processes;
using Atrium.Tool.Registry;
using Microsoft.Extensions.Logging;

namespace Atrium.Tool.Ensure;

/// <summary>
/// Builds the real ensure on Windows and runs it with an administrator check first (exit 1 without elevation). Only a Debug build
/// honours ATRIUM_IT_ROOT, the throwaway data root of the elevated CI tests; release builds always use ProgramData and Program Files.
/// </summary>
[SupportedOSPlatform("windows")]
public static class WindowsEnsureComposition
{
    private const string TestRootVariable = "ATRIUM_IT_ROOT";
    private const string TestProgramSuffix = "-program";
    private const string MutexName = @"Global\AtriumProvisioning";

    public static int Run(EnsureOptions options, SecretRedactor redactor, TextWriter error)
    {
        if (!new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator))
        {
            throw new AtriumToolException(AtriumExitCode.Error, "atrium ensure needs administrator rights; nothing was changed.");
        }

        var layout = Layout();
        using var log = new AtriumLog(redactor, [new TextWriterLogSink(error), new FileLogSink(layout.Logs)], TimeProvider.System);
        var services = new WindowsServiceManager();
        var acl = new WindowsAclWriter();
        var owner = new PortOwner(ListenerOwnerLookup.ListenerProcessIds, ImagePathOf, layout.ProgramBase);
        var platform = new EnsurePlatform(
            services,
            acl,
            new ArpEntryWriter(),
            new EventLogSource(),
            new LegacyDistillDetector(services.Exists, Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData)),
            new TcpPortProbe(),
            owner.Of);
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
            new WindowsProvisioningLock(MutexName, layout.LockFile),
            new RegistryStore(layout.Root, Logger<RegistryStore>(log)),
            DisplayNameTable.Load(),
            redactor,
            Console.Out,
            Logger<EnsureService>(log));
        ensure.RunAsync(options, CancellationToken.None).GetAwaiter().GetResult();
        return (int)AtriumExitCode.Ok;
    }

    private static WindowsAtriumLayout Layout()
    {
#if DEBUG
        var testRoot = Environment.GetEnvironmentVariable(TestRootVariable);
        if (!string.IsNullOrEmpty(testRoot))
        {
            return new WindowsAtriumLayout(testRoot, testRoot + TestProgramSuffix);
        }
#endif
        return WindowsAtriumLayout.Production();
    }

    private static string? ImagePathOf(int pid)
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

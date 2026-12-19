// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.Versioning;
using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Locking;
using Atrium.Tool.Logging;
using Atrium.Tool.Paths;
using Atrium.Tool.Platform.Windows;
using Atrium.Tool.Processes;
using Atrium.Tool.Registry;
using Microsoft.Extensions.Logging;

namespace Atrium.Tool.Ensure;

/// <summary>
/// Builds the real remove on Windows. Started on its own without elevation ("Installed apps" runs the uninstall string as the user),
/// it starts itself again elevated (UAC) and returns that run's exit code; otherwise it requires elevation (exit 1). A refusal or
/// failure is also written to the dated log file and, when started on its own, shown in a message box (exit 4 lists the apps).
/// </summary>
[SupportedOSPlatform("windows")]
public static class WindowsRemoveComposition
{
    private const string CommandName = "atrium remove";
    private const char ArgumentSeparator = ' ';
    private const string RunAsVerb = "runas";
    private const int UacCancelled = 1223;

    public static int Run(bool deleteData, SecretRedactor redactor, TextWriter error)
    {
        if (!Elevation.IsElevated() && InteractiveNotice.StartedOnItsOwn())
        {
            return RunElevated(deleteData);
        }

        Elevation.Require(CommandName);
        var layout = WindowsLayoutResolver.Current();
        using var log = new AtriumLog(redactor, [new TextWriterLogSink(error), new FileLogSink(layout.Logs)], TimeProvider.System);
        var factory = new AtriumLoggerFactory(log);
        try
        {
            Build(layout, factory, Console.Out).Run(deleteData);
        }
        catch (Exception failure)
        {
            using var fileOnly = new AtriumLog(redactor, [new FileLogSink(layout.Logs)], TimeProvider.System);
            fileOnly.CreateLogger(typeof(RemoveService).FullName!).LogError(failure, "atrium remove failed: {Message}", failure.Message);
            InteractiveNotice.Show(failure.Message);
            throw;
        }

        return (int)AtriumExitCode.Ok;
    }

    public static RemoveService Build(AtriumLayout layout, ILoggerFactory factory, TextWriter output) => new(
        layout,
        new WindowsProvisioningLock(WindowsLockProbe.MutexName, layout.LockFile),
        new RegistryStore(layout.Root, factory.CreateLogger<RegistryStore>()),
        new WindowsServiceManager(),
        new ArpEntryWriter(),
        new WindowsTaskScheduler(new ProcessRunner(factory.CreateLogger<ProcessRunner>()), Path.Combine(layout.Admin, "task-work")),
        new UrlSchemeWriter(),
        new WindowsProgramFilesRemover(factory.CreateLogger<WindowsProgramFilesRemover>()),
        new WindowsAclWriter(),
        output,
        factory.CreateLogger<RemoveService>());

    private static int RunElevated(bool deleteData)
    {
        try
        {
            var start = new ProcessStartInfo(Environment.ProcessPath!, deleteData ? RemoveCommand.Name + ArgumentSeparator + RemoveCommand.DeleteDataOption : RemoveCommand.Name)
            {
                UseShellExecute = true,
                Verb = RunAsVerb,
            };
            using var elevated = Process.Start(start)
                ?? throw new AtriumToolException(AtriumExitCode.Error, "The elevated removal did not start. Nothing was changed.");
            elevated.WaitForExit();
            return elevated.ExitCode;
        }
        catch (Win32Exception cancelled) when (cancelled.NativeErrorCode == UacCancelled)
        {
            return (int)AtriumExitCode.Error;
        }
    }
}

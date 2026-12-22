// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Apps;
using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Ensure;
using Atrium.Tool.Locking;
using Atrium.Tool.Logging;
using Atrium.Tool.Status;
using Microsoft.Extensions.Logging;

namespace Atrium.Tool;

/// <summary>
/// Entry point of the atrium provisioning tool: runs the command and turns every failure into an exit code, a tool failure into its
/// own code and any other error into exit 1, both written through the redacting logger so no secret reaches standard error; an
/// unhandled error on another thread is logged the same way before the runtime ends the process.
/// </summary>
/// <param name="args">Command-line arguments of the tool.</param>
public static class Program
{
    private const string LinuxNotYetText = "Atrium on Linux follows in a later phase; nothing was changed.";
    private const string UnhandledErrorText = "Unhandled error; nothing further was done.";

    public static int Main(string[] args) => Run(args, Console.Error, Dispatch);

    public static int Run(string[] args, TextWriter error, Func<string[], AtriumLog, int> dispatch)
    {
        using var log = new AtriumLog(new SecretRedactor(), [new TextWriterLogSink(error)], TimeProvider.System);
        var logger = log.CreateLogger(typeof(Program).FullName!);
        UnhandledExceptionEventHandler onUnhandled = (_, e) => logger.LogCritical(e.ExceptionObject as Exception, UnhandledErrorText);
        AppDomain.CurrentDomain.UnhandledException += onUnhandled;
        try
        {
            return dispatch(args, log);
        }
        catch (AtriumToolException failure)
        {
            logger.LogError("{Message}", failure.Message);
            return (int)failure.Code;
        }
        catch (Exception failure)
        {
            logger.LogCritical(failure, UnhandledErrorText);
            return (int)AtriumExitCode.Error;
        }
        finally
        {
            AppDomain.CurrentDomain.UnhandledException -= onUnhandled;
        }
    }

    private static int Dispatch(string[] args, AtriumLog log)
    {
        var commands = new AtriumCommands(
            options => Ensure(options, log),
            options => Status(options, log),
            LockProbe,
            options => RegisterApp(options, log),
            (app, deleteData) => UnregisterApp(app, deleteData, log),
            deleteData => Remove(deleteData, log),
            DevProvision(log),
            options => Models(options, log),
            options => Backup(options, log),
            options => Restore(options, log),
            () => RotateRecoveryKey(log),
            target => BackupTarget(target, log));
        var docker = !OperatingSystem.IsWindows() && Platform.Docker.DockerSettings.IsActive;
        return AtriumCommandLine.Invoke(args, docker ? Platform.Docker.DockerCommands.Restrict(commands) : commands, Console.Error);
    }

#if DEBUG
    private static Func<DevProvisionOptions, int>? DevProvision(AtriumLog log) => options => DevProvisionComposition.Run(options, log);
#else
    private static Func<DevProvisionOptions, int>? DevProvision(AtriumLog log) => null;
#endif

    private static int RegisterApp(RegisterAppOptions options, AtriumLog log) =>
        OperatingSystem.IsWindows()
            ? WindowsRegisterAppComposition.Run(options, log.Redactor, Console.Error)
            : Platform.Docker.DockerSettings.IsActive
                ? Platform.Docker.DockerRegisterAppComposition.Run(options, log.Redactor, Console.Error)
                : Platform.Linux.LinuxRegisterAppComposition.Run(options, log.Redactor, Console.Error);

    private static int UnregisterApp(AppId app, bool deleteData, AtriumLog log) =>
        OperatingSystem.IsWindows()
            ? WindowsUnregisterAppComposition.Run(app, deleteData, log.Redactor, Console.Error)
            : Platform.Docker.DockerSettings.IsActive
                ? Platform.Docker.DockerUnregisterAppComposition.Run(app, log.Redactor, Console.Error)
                : Platform.Linux.LinuxUnregisterAppComposition.Run(app, deleteData, log.Redactor, Console.Error);

    private static int Models(ModelsOptions options, AtriumLog log) =>
        OperatingSystem.IsWindows()
            ? WindowsModelsComposition.Run(options, log.Redactor, Console.Error)
            : Platform.Linux.LinuxModelsComposition.Run(options, log.Redactor, Console.Error);

    private static int Backup(BackupOptions options, AtriumLog log) =>
        OperatingSystem.IsWindows()
            ? WindowsBackupComposition.Run(options, log.Redactor, Console.Error)
            : Platform.Linux.LinuxBackupComposition.Run(options, log.Redactor, Console.Error);

    private static int Restore(Atrium.Tool.Restore.RestoreOptions options, AtriumLog log) =>
        OperatingSystem.IsWindows()
            ? Atrium.Tool.Restore.WindowsRestoreComposition.Run(options, log.Redactor, Console.Error)
            : Platform.Linux.LinuxRestoreComposition.Run(options, log.Redactor, Console.Error);

    private static int RotateRecoveryKey(AtriumLog log) =>
        OperatingSystem.IsWindows()
            ? WindowsRecoveryKeyComposition.Run(log.Redactor, Console.Error)
            : Platform.Linux.LinuxRecoveryKeyComposition.Run(log.Redactor, Console.Error);

    private static int BackupTarget(string? target, AtriumLog log) =>
        OperatingSystem.IsWindows()
            ? WindowsBackupTargetComposition.Run(target, log.Redactor, Console.Error)
            : Platform.Linux.LinuxBackupTargetComposition.Run(target, log.Redactor, Console.Error);

    private static int Remove(bool deleteData, AtriumLog log) =>
        OperatingSystem.IsWindows()
            ? WindowsRemoveComposition.Run(deleteData, log.Redactor, Console.Error)
            : Platform.Linux.LinuxRemoveComposition.Run(deleteData, log.Redactor, Console.Error);

    private static int LockProbe(int holdMilliseconds, string recordFile) =>
        OperatingSystem.IsWindows()
            ? WindowsLockProbe.Run(holdMilliseconds, recordFile)
            : throw new AtriumToolException(AtriumExitCode.Error, LinuxNotYetText);

    private static int Status(StatusOptions options, AtriumLog log) =>
        OperatingSystem.IsWindows()
            ? WindowsStatusComposition.Run(options, log, Console.Out)
            : Platform.Linux.LinuxStatusComposition.Run(options, log, Console.Out);

    private static int Ensure(EnsureOptions options, AtriumLog log) =>
        OperatingSystem.IsWindows()
            ? WindowsEnsureComposition.Run(options, log.Redactor, Console.Error)
            : Platform.Docker.DockerSettings.IsActive
                ? Platform.Docker.DockerEnsureComposition.Run(log.Redactor, Console.Error)
                : Platform.Linux.LinuxEnsureComposition.Run(options, log.Redactor, Console.Error);
}

// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.CommandLine;
using Atrium.Tool.Constants;
using Atrium.Tool.Ensure;
using Atrium.Tool.Status;

namespace Atrium.Tool.Cli;

/// <summary>
/// Parses the atrium command line and calls the matching command. A parse error or a missing command writes the help hint to
/// standard error and is exit 2; failures of the command itself are not caught here but reach the entry point unchanged.
/// </summary>
public static class AtriumCommandLine
{
    private const string EnsureCommand = "ensure";
    private const string StatusCommand = "status";
    private const string LockProbeCommand = "dev-lock-probe";
    private const string RecoveryKeyInteractive = "interactive";
    private const string RecoveryKeyDefer = "defer";
    private const string ParentFolder = "..";

    public static int Invoke(string[] args, AtriumCommands commands, TextWriter error)
    {
        var payload = new Option<string>("--payload") { Description = "Bundled payload folder; the folder above the tool by default." };
        var language = new Option<string?>("--language") { Description = "Setup language (tag or LCID) for the service names." };
        var appHint = new Option<string?>("--app-hint") { Description = "App id of the calling setup." };
        var allowLegacy = new Option<bool>("--allow-legacy-distill") { Description = "Install beside an old Distill structure." };
        var recoveryKey = new Option<string>("--recovery-key") { Description = "interactive: create the recovery key now; defer: later (default).", DefaultValueFactory = _ => RecoveryKeyDefer };
        recoveryKey.AcceptOnlyFromAmong(RecoveryKeyInteractive, RecoveryKeyDefer);
        var relabel = new Option<bool>("--relabel") { Description = "Set the service names to --language again." };
        var ensureCommand = new Command(EnsureCommand, "Install, update or repair Atrium from the bundled payload.")
        {
            payload, language, appHint, allowLegacy, relabel, recoveryKey,
        };
        ensureCommand.SetAction(parsed => commands.Ensure(new EnsureOptions(
            parsed.GetValue(payload) ?? Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, ParentFolder)),
            parsed.GetValue(language),
            parsed.GetValue(appHint),
            parsed.GetValue(allowLegacy),
            parsed.GetValue(relabel),
            parsed.GetValue(recoveryKey) == RecoveryKeyInteractive)));

        var publicOnly = new Option<bool>("--public") { Description = "Leave out admin data; for any user." };
        var json = new Option<bool>("--json") { Description = "Write JSON." };
        var statusCommand = new Command(StatusCommand, "Show the health of Atrium, its apps and the nightly backup.") { publicOnly, json };
        statusCommand.SetAction(parsed => commands.Status(new StatusOptions(parsed.GetValue(publicOnly), parsed.GetValue(json))));

        var root = new RootCommand("Atrium: shared PostgreSQL and speech recognition for the apps on this computer.") { ensureCommand, statusCommand };
        if (commands.RegisterApp is { } registerApp)
        {
            root.Subcommands.Add(RegisterAppCommand.Create(registerApp));
        }

        if (commands.UnregisterApp is { } unregisterApp)
        {
            root.Subcommands.Add(UnregisterAppCommand.Create(unregisterApp));
        }

        if (commands.Remove is { } remove)
        {
            root.Subcommands.Add(RemoveCommand.Create(remove));
        }

        if (commands.Models is { } models)
        {
            root.Subcommands.Add(ModelsCommand.Create(models));
        }

        if (commands.RotateRecoveryKey is { } rotate)
        {
            root.Subcommands.Add(RotateRecoveryKeyCommand.Create(rotate));
        }

        if (commands.BackupTarget is { } backupTarget)
        {
            root.Subcommands.Add(BackupTargetCommand.Create(backupTarget));
        }

        if (commands.Backup is { } backup)
        {
            root.Subcommands.Add(BackupCommand.Create(backup));
        }

        if (commands.Restore is { } restore)
        {
            root.Subcommands.Add(RestoreCommand.Create(restore));
        }

        if (commands.DevProvision is { } devProvision)
        {
            root.Subcommands.Add(DevProvisionCommand.Create(devProvision));
        }

#if DEBUG
        if (commands.LockProbe is { } lockProbe)
        {
            var hold = new Option<int>("--hold-ms") { Required = true };
            var record = new Option<string>("--record") { Required = true };
            var probe = new Command(LockProbeCommand) { hold, record };
            probe.Hidden = true;
            probe.SetAction(parsed => lockProbe(parsed.GetValue(hold), parsed.GetValue(record)!));
            root.Subcommands.Add(probe);
        }
#endif
        var result = root.Parse(args);
        if (result.Errors.Count > 0 || result.CommandResult.Command == root)
        {
            foreach (var parseError in result.Errors)
            {
                error.WriteLine(parseError.Message);
            }

            error.WriteLine("Usage: atrium ensure [--payload <folder>] [--language <tag|lcid>] [--app-hint <app>] [--allow-legacy-distill] [--relabel]");
            error.WriteLine("       atrium status [--public] [--json]");
            error.WriteLine("       " + RegisterAppCommand.Usage);
            error.WriteLine("       " + UnregisterAppCommand.Usage);
            error.WriteLine("       " + ModelsCommand.Usage);
            error.WriteLine("       " + BackupCommand.Usage);
            error.WriteLine("       " + BackupTargetCommand.Usage);
            error.WriteLine("       " + RotateRecoveryKeyCommand.Usage);
            error.WriteLine("       " + RestoreCommand.Usage);
            error.WriteLine("       " + RemoveCommand.Usage);
            error.WriteLine("       " + DevProvisionCommand.Usage);
            return (int)AtriumExitCode.Usage;
        }

        return result.Invoke(new InvocationConfiguration { EnableDefaultExceptionHandler = false, Error = error });
    }
}

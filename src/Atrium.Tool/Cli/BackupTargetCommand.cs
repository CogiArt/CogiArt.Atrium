// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.CommandLine;

namespace Atrium.Tool.Cli;

/// <summary>
/// The <c>backup-target</c> command line: sets (<c>--set &lt;folder&gt;</c>) or clears (<c>--clear</c>) the second backup target.
/// </summary>
public static class BackupTargetCommand
{
    public const string Usage = "atrium backup-target (--set <folder-or-share> | --clear)";

    /// <param name="run">Runs the change (the new target, null to clear) and returns the exit code.</param>
    public static Command Create(Func<string?, int> run)
    {
        var set = new Option<string?>("--set") { Description = "Folder on another disk, or a network share, that receives a copy of every backup." };
        var clear = new Option<bool>("--clear") { Description = "Stop copying backups to a second target." };
        var command = new Command("backup-target", "Set or clear the second backup target.") { set, clear };
        command.Validators.Add(result =>
        {
            if (result.GetValue(clear) == (result.GetValue(set) is not null))
            {
                result.AddError("Give exactly one of --set <folder> or --clear.");
            }
        });
        command.SetAction(parsed => run(parsed.GetValue(clear) ? null : parsed.GetValue(set)));
        return command;
    }
}

// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.CommandLine;

namespace Atrium.Tool.Cli;

/// <summary>
/// The <c>remove</c> command line (spec §8.7), the uninstall string of the "Installed apps" entry.
/// </summary>
public static class RemoveCommand
{
    public const string Usage = "atrium remove [--delete-data]";

    public const string Name = "remove";
    public const string DeleteDataOption = "--delete-data";

    /// <param name="run">Runs the removal (delete data) and returns the exit code.</param>
    public static Command Create(Func<bool, int> run)
    {
        var deleteData = new Option<bool>(DeleteDataOption) { Description = "Also delete the cluster, backups, speech models and admin folder." };
        var command = new Command(Name, "Remove Atrium; refused while apps are registered; keeps data unless --delete-data.") { deleteData };
        command.SetAction(parsed => run(parsed.GetValue(deleteData)));
        return command;
    }
}

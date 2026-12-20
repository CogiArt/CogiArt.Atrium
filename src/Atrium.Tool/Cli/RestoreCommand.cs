// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.CommandLine;
using Atrium.Tool.Apps;
using Atrium.Tool.Restore;

namespace Atrium.Tool.Cli;

/// <summary>
/// The <c>restore</c> command line: replaces one registered app's database from a backup file.
/// </summary>
public static class RestoreCommand
{
    public const string Usage = "atrium restore --app <id> --backup <file> [--recovery-key-prompt]";

    /// <param name="run">Runs the restore and returns the exit code.</param>
    public static Command Create(Func<RestoreOptions, int> run)
    {
        var app = new Option<string>("--app") { Required = true, Description = "App id; the app must be registered on this computer." };
        var backup = new Option<string>("--backup") { Required = true, Description = "Path of the .atrbak file." };
        var prompt = new Option<bool>("--recovery-key-prompt") { Description = "Ask for the recovery key (restore on a new computer)." };
        var appMade = new Option<bool>("--confirm-app-made") { Description = "Allow a backup from the app-made folder, which the app itself wrote." };
        var command = new Command("restore", "Replace an app's database with the contents of a backup.") { app, backup, prompt, appMade };
        command.SetAction(parsed => run(new RestoreOptions(AppId.Parse(parsed.GetValue(app)!), parsed.GetValue(backup)!, parsed.GetValue(prompt), parsed.GetValue(appMade))));
        return command;
    }
}

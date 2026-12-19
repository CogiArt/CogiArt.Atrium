// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.CommandLine;
using Atrium.Tool.Apps;
using Atrium.Tool.Backup;

namespace Atrium.Tool.Cli;

/// <summary>
/// The <c>backup</c> command line: one encrypted backup file per chosen app (<c>--app &lt;id&gt;</c> or <c>--all</c>).
/// </summary>
public static class BackupCommand
{
    public const string Usage = "atrium backup (--app <id> | --all) [--reason nightly|pre-upgrade|pre-app-update|pre-delete|pre-restore]";

    /// <param name="run">Runs the backup and returns the exit code.</param>
    public static Command Create(Func<BackupOptions, int> run)
    {
        var app = new Option<string?>("--app") { Description = "Back up this app only." };
        var all = new Option<bool>("--all") { Description = "Back up every registered app." };
        var reason = new Option<string>("--reason") { Description = "Why the backup is made.", DefaultValueFactory = _ => BackupReasons.Nightly };
        var command = new Command("backup", "Write an encrypted backup of one app or of every registered app.") { app, all, reason };
        command.Validators.Add(result =>
        {
            if (result.GetValue(all) == (result.GetValue(app) is not null))
            {
                result.AddError("Give exactly one of --app <id> or --all.");
            }
        });
        command.SetAction(parsed => run(new BackupOptions(
            parsed.GetValue(app) is { } id ? [AppId.Parse(id)] : null,
            parsed.GetValue(reason)!)));
        return command;
    }
}

// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.CommandLine;
using Atrium.Tool.Apps;

namespace Atrium.Tool.Cli;

/// <summary>
/// The <c>unregister-app</c> command line (spec §8.7): an invalid app id is a usage error (exit 2).
/// </summary>
public static class UnregisterAppCommand
{
    public const string Usage = "atrium unregister-app --app <id> [--delete-data]";

    private const string Name = "unregister-app";

    /// <param name="run">Runs the unregistration (app, delete data) and returns the exit code.</param>
    public static Command Create(Func<AppId, bool, int> run)
    {
        var app = new Option<string>("--app") { Required = true, Description = "App id." };
        var deleteData = new Option<bool>(RemoveCommand.DeleteDataOption) { Description = "Drop the app's databases and role instead of keeping them." };
        var command = new Command(Name, "Unregister an app; keeps its data unless --delete-data; removes Atrium when no app is left.") { app, deleteData };
        command.SetAction(parsed => run(AppId.Parse(parsed.GetValue(app)!), parsed.GetValue(deleteData)));
        return command;
    }
}

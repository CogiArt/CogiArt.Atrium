// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.CommandLine;
using Atrium.Tool.Apps;

namespace Atrium.Tool.Cli;

/// <summary>
/// The <c>models add|remove</c> command line: changes the speech models an app needs; add installs the model, remove deletes it when no
/// app needs it any more.
/// </summary>
public static class ModelsCommand
{
    public const string Usage = "atrium models add --app <id> --model <id> [--no-download] | atrium models remove --app <id> --model <id>";

    /// <param name="run">Runs the change and returns the exit code.</param>
    public static Command Create(Func<ModelsOptions, int> run)
    {
        var command = new Command("models", "Change the speech models an app needs.");
        command.Subcommands.Add(Verb("add", "Record that an app needs a model and install it.", add: true, run));
        command.Subcommands.Add(Verb("remove", "Record that an app no longer needs a model; the model is deleted when no app needs it.", add: false, run));
        return command;
    }

    private static Command Verb(string name, string description, bool add, Func<ModelsOptions, int> run)
    {
        var app = new Option<string>("--app") { Required = true, Description = "App id." };
        var model = new Option<string>("--model") { Required = true, Description = "Model id." };
        var noDownload = new Option<bool>("--no-download") { Description = "Record the need but download nothing." };
        var verb = new Command(name, description) { app, model };
        if (add)
        {
            verb.Options.Add(noDownload);
        }

        verb.SetAction(parsed => run(new ModelsOptions(add, AppId.Parse(parsed.GetValue(app)!), parsed.GetValue(model)!, add && parsed.GetValue(noDownload))));
        return verb;
    }
}

// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.CommandLine;
using Atrium.Tool.Apps;

namespace Atrium.Tool.Cli;

/// <summary>
/// The <c>dev-provision</c> command line (spec §8.14): an invalid app id is a usage error (exit 2); the administrator password never
/// is an argument.
/// </summary>
public static class DevProvisionCommand
{
    public const string Usage = "atrium dev-provision --app <id> --target \"Host=localhost;Port=5434[;Username=postgres]\" --project <csproj>";

    private const string Name = "dev-provision";

    /// <param name="run">Runs the provisioning and returns the exit code.</param>
    public static Command Create(Func<DevProvisionOptions, int> run)
    {
        var app = new Option<string>("--app") { Required = true, Description = "App id." };
        var target = new Option<string>("--target") { Required = true, Description = "Host and port of your development server, without a password." };
        var project = new Option<string>("--project") { Required = true, Description = "The app's project file with a UserSecretsId." };
        var command = new Command(Name, "Developer machines only: create an app's database on your own server and write its user secrets.") { app, target, project };
        command.SetAction(parsed => run(new DevProvisionOptions(AppId.Parse(parsed.GetValue(app)!), parsed.GetValue(target)!, parsed.GetValue(project)!)));
        return command;
    }
}

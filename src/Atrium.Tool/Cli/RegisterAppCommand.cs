// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.CommandLine;
using Atrium.Tool.Apps;

namespace Atrium.Tool.Cli;

/// <summary>
/// The <c>register-app</c> command line (spec §8.6): parses the options into <see cref="RegisterAppOptions"/>; an invalid app id or
/// database name is a usage error (exit 2). The key ring certificate password is only ever named by a file.
/// </summary>
public static class RegisterAppCommand
{
    public const string Usage =
        "atrium register-app --app <id> --service-account <sid|account|uid[:gid]> --service-name <name> --secrets-out <folder> [--models a,b] "
        + "[--database <name>] [--keyring-dir <folder>] [--keyring-cert <file>] [--keyring-cert-password-file <file>] [--app-version <v>] "
        + "[--no-model-download] [--rotate-password]";

    private const string Name = "register-app";
    private const char ModelSeparator = ',';

    /// <param name="run">Runs the registration and returns the exit code.</param>
    public static Command Create(Func<RegisterAppOptions, int> run)
    {
        var app = new Option<string>("--app") { Required = true, Description = "App id." };
        var account = new Option<string>("--service-account") { Required = true, Description = "SID or account of the app's service; in Docker the numeric uid[:gid] of the app container." };
        var service = new Option<string>("--service-name") { Required = true, Description = "Name of the app's service." };
        var secretsOut = new Option<string>("--secrets-out") { Required = true, Description = "Folder for the app's own credentials." };
        var models = new Option<string?>("--models") { Description = "Speech models the app needs, comma separated; downloaded when given; omitted keeps the registered ones." };
        var database = new Option<string?>("--database") { Description = "Database name; the app id by default." };
        var keyringDir = new Option<string?>("--keyring-dir") { Description = "The app's key ring folder." };
        var keyringCert = new Option<string?>("--keyring-cert") { Description = "The key ring certificate file." };
        var keyringPassword = new Option<string?>("--keyring-cert-password-file") { Description = "File holding the certificate password." };
        var appVersion = new Option<string?>("--app-version") { Description = "Version of the app being installed." };
        var noDownload = new Option<bool>("--no-model-download") { Description = "Record the models but download nothing." };
        var minVersion = new Option<string?>("--atrium-min-version") { Description = "Oldest Atrium version the app accepts (exit 13 when the installed one is older)." };
        var rotate = new Option<bool>("--rotate-password") { Description = "Set a new database password." };
        var command = new Command(Name, "Create or repair an app's database, role, secrets and registry entry.")
        {
            app, account, service, secretsOut, models, database, keyringDir, keyringCert, keyringPassword, appVersion, noDownload, rotate, minVersion,
        };
        command.SetAction(parsed => run(new RegisterAppOptions(
            AppId.Parse(parsed.GetValue(app)!),
            parsed.GetValue(account)!,
            parsed.GetValue(service)!,
            parsed.GetValue(secretsOut)!,
            parsed.GetValue(models)?.Split(ModelSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries),
            parsed.GetValue(database) is { } name ? DatabaseName.Parse(name) : null,
            parsed.GetValue(keyringDir),
            parsed.GetValue(keyringCert),
            parsed.GetValue(keyringPassword),
            parsed.GetValue(appVersion),
            parsed.GetValue(rotate),
            parsed.GetValue(noDownload),
            parsed.GetValue(minVersion))));
        return command;
    }
}

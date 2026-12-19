// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Constants;
using Atrium.Tool.Logging;
using Atrium.Tool.Postgres;
using Microsoft.Extensions.Logging;

namespace Atrium.Tool.Apps;

/// <summary>
/// Builds the real dev-provision for Windows and Linux: no elevation, no Atrium layout; the user secrets go to the folder that
/// <c>dotnet user-secrets</c> uses on that platform.
/// </summary>
public static class DevProvisionComposition
{
    private const string WindowsSecretsFolder = "Microsoft";
    private const string WindowsSecretsSubfolder = "UserSecrets";
    private const string UnixSecretsFolder = ".microsoft";
    private const string UnixSecretsSubfolder = "usersecrets";

    /// <param name="options">Parsed command line.</param>
    /// <param name="log">Shared log of this run.</param>
    public static int Run(DevProvisionOptions options, AtriumLog log)
    {
        var root = OperatingSystem.IsWindows()
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), WindowsSecretsFolder, WindowsSecretsSubfolder)
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), UnixSecretsFolder, UnixSecretsSubfolder);
        var service = new DevProvisionService(
            connection => new ConnectionStringPostgresAdmin(connection),
            () => Environment.GetEnvironmentVariable(DevProvisionService.PasswordVariable),
            root,
            log.Redactor,
            new AtriumLoggerFactory(log).CreateLogger<DevProvisionService>());
        service.RunAsync(options, CancellationToken.None).GetAwaiter().GetResult();
        return (int)AtriumExitCode.Ok;
    }
}

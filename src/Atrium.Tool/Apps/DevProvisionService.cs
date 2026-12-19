// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Globalization;
using System.Net;
using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Logging;
using Atrium.Tool.Postgres;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Atrium.Tool.Apps;

/// <summary>
/// <c>atrium dev-provision</c> (spec §8.14): creates the app's role and database on a developer's own PostgreSQL server like
/// register-app (without the backup role grant) and writes the connection string into the project's user secrets. The administrator
/// password only comes from the environment; a target with a password is a usage error (exit 2). A server that belongs to Atrium is
/// refused (exit 1): one that has any atrium_* role, or a local one whose data folder holds the Atrium cluster marker. Never reads or
/// writes the Atrium registry or admin folder.
/// </summary>
/// <param name="adminFactory">Superuser connection for a full connection string.</param>
/// <param name="adminPassword">Reads the administrator password from the environment; null when it is not set.</param>
/// <param name="userSecretsRoot">Folder that holds the user secrets of all projects (per user).</param>
/// <param name="redactor">Receives every secret before it can reach a log.</param>
/// <param name="logger">Progress log.</param>
public sealed class DevProvisionService(
    Func<string, IPostgresAdmin> adminFactory,
    Func<string?> adminPassword,
    string userSecretsRoot,
    SecretRedactor redactor,
    ILogger<DevProvisionService> logger)
{
    public const string PasswordVariable = "ATRIUM_DEV_PG_ADMIN";
    private const string DefaultAdminUser = "postgres";
    private const string ConnectionStringKey = "ConnectionStrings:Default";
    private const string LocalHostName = "localhost";
    private const char SocketPathStart = '/';
    private const char HostListSeparator = ',';
    private const int ConnectTimeoutSeconds = 5;
    private const string DataDirectorySql = "SHOW data_directory";
    private const string AtriumRolesSql = "SELECT count(*) FROM pg_catalog.pg_roles WHERE rolname LIKE 'atrium\\_%'";
    private static readonly string[] AllowedTargetKeys = ["Host", "Port", "Username"];

    public async Task RunAsync(DevProvisionOptions options, CancellationToken cancellationToken)
    {
        var target = ParseTarget(options.Target);
        var password = adminPassword();
        if (string.IsNullOrEmpty(password))
        {
            throw new AtriumToolException(AtriumExitCode.Usage, $"Set the administrator password in the environment variable {PasswordVariable}.");
        }

        redactor.Register(password);
        var secrets = UserSecretsFile.Load(options.Project, userSecretsRoot);
        var host = target.Host!;
        var local = IsLocal(host);
        target.Username = string.IsNullOrEmpty(target.Username) ? DefaultAdminUser : target.Username;
        if (string.Equals(target.Username, options.App.Value, StringComparison.Ordinal))
        {
            throw new AtriumToolException(AtriumExitCode.Usage, $"The app id must differ from the administrator '{target.Username}'.");
        }

        target.Password = password;
        target.Database = NpgsqlPostgresAdmin.MaintenanceDatabase;
        target.Pooling = false;
        target.Timeout = ConnectTimeoutSeconds;
        target.SslMode = local ? target.SslMode : SslMode.Require;
        var admin = adminFactory(target.ConnectionString);
        await RefuseAtriumServerAsync(admin, host, local, cancellationToken).ConfigureAwait(false);

        var credentials = await new AppProvisioner(admin, redactor, grantBackupRole: false)
            .EnsureAsync(options.App, DatabaseName.From(options.App), newPassword: true, cancellationToken).ConfigureAwait(false);
        var app = new NpgsqlConnectionStringBuilder
        {
            Host = host,
            Port = target.Port,
            Username = credentials.Role,
            Password = credentials.NewPassword,
            Database = credentials.Database.Value,
        }.ConnectionString;
        redactor.Register(app);
        secrets.Write(ConnectionStringKey, app);
        logger.LogInformation("Provisioned {App} on {Host}:{Port} and wrote {Key} to the user secrets.", options.App.Value, host, target.Port, ConnectionStringKey);
    }

    private static NpgsqlConnectionStringBuilder ParseTarget(string raw)
    {
        NpgsqlConnectionStringBuilder target;
        try
        {
            target = new NpgsqlConnectionStringBuilder(raw);
        }
        catch (ArgumentException bad)
        {
            throw new AtriumToolException(AtriumExitCode.Usage, $"The target is not a connection string: {bad.Message}");
        }

        var problem = !string.IsNullOrEmpty(target.Password) || !string.IsNullOrEmpty(target.Passfile)
                ? $"The target must not carry a password; set {PasswordVariable} instead."
            : target.Keys.Cast<string>().FirstOrDefault(key => !AllowedTargetKeys.Contains(key, StringComparer.OrdinalIgnoreCase)) is { } extra
                ? $"The target may only name Host, Port and Username, not '{extra}'."
            : string.IsNullOrEmpty(target.Host) || target.Host.Contains(HostListSeparator)
                ? "The target needs exactly one Host."
            : null;
        return problem is null ? target : throw new AtriumToolException(AtriumExitCode.Usage, problem);
    }

    private async Task RefuseAtriumServerAsync(IPostgresAdmin admin, string host, bool local, CancellationToken cancellationToken)
    {
        var atriumRoles = Convert.ToInt64(await admin.ScalarAsync(AtriumRolesSql, cancellationToken).ConfigureAwait(false), CultureInfo.InvariantCulture);
        var dataDir = local ? await admin.ScalarAsync(DataDirectorySql, cancellationToken).ConfigureAwait(false) as string : null;
        var marked = dataDir is not null && File.Exists(Path.Combine(dataDir, AtriumNames.ClusterMarkerFile));
        if (atriumRoles > 0 || marked)
        {
            throw new AtriumToolException(AtriumExitCode.Error, $"The server at {host} belongs to Atrium; dev-provision only works on your own development server. Nothing was changed.");
        }

        logger.LogDebug("The server at {Host} is not an Atrium cluster.", host);
    }

    private static bool IsLocal(string host) =>
        host.StartsWith(SocketPathStart)
        || string.Equals(host, LocalHostName, StringComparison.OrdinalIgnoreCase)
        || (IPAddress.TryParse(host, out var address) && IPAddress.IsLoopback(address));
}

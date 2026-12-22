// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Text.RegularExpressions;
using Atrium.Tool.Apps;
using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Locking;
using Atrium.Tool.Logging;
using Atrium.Tool.Postgres;
using Atrium.Tool.Registry;
using Microsoft.Extensions.Logging;
using Npgsql;

namespace Atrium.Tool.Platform.Docker;

/// <summary>
/// <c>atrium register-app</c> in the Docker flavour, run on every <c>compose up</c>: the app's login role with a password and its own
/// database in the PostgreSQL container, the connection string as key-per-file in the app's secrets volume, and the registry entry.
/// pg_hba.conf belongs to the container and is not touched; speech keys, key rings and backup keys are not written.
/// An app that was unregistered gets its retained database back (<see cref="RetainedDatabases"/>).
/// The secrets file is the truth: a registered app keeps the password found there and it is set on the role again, so the two cannot
/// drift apart. A new password is set when the app is not registered, its role is missing, the file holds no usable password or a
/// rotation is asked for; the old file is deleted first, so a crash leaves "missing" and the next run repairs it.
/// When the registry write fails, the folder goes back to its original owner and mode while the new secrets files stay, and the next run repairs it.
/// </summary>
/// <param name="layout">Docker layout.</param>
/// <param name="provisioningLock">Serialises provisioning runs.</param>
/// <param name="store">The registry.</param>
/// <param name="adminFactory">Connects to the PostgreSQL container as the superuser on a port.</param>
/// <param name="secrets">The app's secrets volume.</param>
/// <param name="postgresHost">Service name of the PostgreSQL container, written into the connection string.</param>
/// <param name="redactor">Receives every secret before it can reach a log.</param>
/// <param name="time">Clock for the registration time.</param>
/// <param name="logger">Progress log.</param>
public sealed partial class DockerRegisterAppService(
    DockerAtriumLayout layout,
    IProvisioningLock provisioningLock,
    IRegistryStore store,
    Func<int, IPostgresAdmin> adminFactory,
    DockerSecretsWriter secrets,
    string postgresHost,
    SecretRedactor redactor,
    TimeProvider time,
    ILogger<DockerRegisterAppService> logger)
{
    public async Task<AppCredentials> RunAsync(RegisterAppOptions options, CancellationToken cancellationToken)
    {
        var account = CheckArguments(options);
        using var held = provisioningLock.Acquire(TimeSpan.FromMinutes(AtriumDefaults.LockWaitMinutes));
        var registry = store.Read();
        if (registry is null || registry.Removed)
        {
            throw new AtriumToolException(AtriumExitCode.Error, "Atrium is not installed here; run the atrium-provision job (ensure) first. Nothing was changed.");
        }

        AtriumMinVersion.Require(options.AtriumMinVersion, registry.AtriumVersion);
        var app = options.App;
        var role = app.Value;
        var database = options.Database ?? DatabaseName.From(app);
        var existing = registry.Apps.FirstOrDefault(entry => string.Equals(entry.Id, app.Value, StringComparison.Ordinal));
        CheckAgainstRegistry(registry, existing, database, account);
        secrets.Validate(options.SecretsOut, app, registry.Apps);
        var target = Path.GetFullPath(options.SecretsOut);
        var admin = adminFactory(registry.Postgres.Port);
        await PostgresHealth.WaitUntilHealthyAsync(admin, DockerSettings.HealthTimeout, DockerSettings.HealthInterval, cancellationToken).ConfigureAwait(false);
        var provisioner = new AppProvisioner(admin, redactor);
        var (databaseExists, roleExists) = await provisioner.InspectAsync(app, database, cancellationToken).ConfigureAwait(false);
        if (existing is not null && !databaseExists)
        {
            await RefuseStaleRegistryAsync(admin, database, role, cancellationToken).ConfigureAwait(false);
        }

        using var claim = secrets.Claim(target, account);
        var connection = secrets.ReadConnection(target);
        if (connection?.Username is { Length: > 0 } owner && !string.Equals(owner, role, StringComparison.Ordinal))
        {
            throw new AtriumToolException(AtriumExitCode.Error, $"'{target}' holds the secrets of another app; give every app its own volume. Nothing was changed.");
        }

        var retained = existing is null
            ? await RetainedDatabases.ReattachAsync(admin, registry, app, database, logger, cancellationToken).ConfigureAwait(false)
            : null;
        var kept = existing is not null && roleExists && !options.RotatePassword ? KeptPassword(connection) : null;
        if (kept is null)
        {
            secrets.DeleteConnectionString(target);
        }

        var credentials = await provisioner.EnsureAsync(app, database, kept is null, cancellationToken).ConfigureAwait(false);
        var password = credentials.NewPassword ?? kept!;
        if (credentials.NewPassword is null)
        {
            await admin.ExecuteAsync(AppSqlBuilder.SetPassword(role, ScramVerifier.Create(password)), cancellationToken).ConfigureAwait(false);
        }

        secrets.Write(target, account.ToString(), Values(registry.Postgres.Port, database, role, password));
        var apps = registry.Apps.Where(other => other != existing).Append(Entry(options, database, account, target, existing, registry)).ToList();
        store.Write(registry with
        {
            Apps = apps,
            Retained = retained is null ? registry.Retained : registry.Retained.Where(other => other != retained).ToList(),
        });
        claim.HandOver();
        logger.LogInformation("Registered app {App}: {Credentials}, {Kind}.", app.Value, credentials, existing is null ? "new" : "repaired");
        return credentials;
    }

    private static async Task RefuseStaleRegistryAsync(IPostgresAdmin admin, DatabaseName database, string role, CancellationToken cancellationToken)
    {
        var kept = await admin.FirstColumnAsync(AppSqlBuilder.RetainedDatabases(database.Value, role), cancellationToken).ConfigureAwait(false);
        if (kept.Count > 0)
        {
            throw new AtriumToolException(
                AtriumExitCode.Error,
                $"'{role}' is registered, but its database '{database}' is missing while '{string.Join("', '", kept)}' exists: the registry is older than the data. Run unregister-app, then register-app, to attach the newest one again. Nothing was changed.");
        }
    }

    private static UnixAccount CheckArguments(RegisterAppOptions options)
    {
        var unsupported = options.Models is not null ? "--models"
            : options.KeyringDir is not null ? "--keyring-dir"
            : options.KeyringCertFile is not null ? "--keyring-cert"
            : options.KeyringCertPasswordFile is not null ? "--keyring-cert-password-file"
            : null;
        var problem = unsupported is not null
            ? $"{unsupported} is not supported in the Docker flavour yet. Nothing was changed."
            : RegisterAppArguments.Problem(options);
        return problem is null
            ? UnixAccount.Parse(options.ServiceAccount)
            : throw new AtriumToolException(AtriumExitCode.Usage, problem);
    }

    private static void CheckAgainstRegistry(AtriumRegistry registry, AppEntry? existing, DatabaseName database, UnixAccount account)
    {
        if (existing is not null && !string.Equals(existing.Database, database.Value, StringComparison.Ordinal))
        {
            throw new AtriumToolException(
                AtriumExitCode.Error,
                $"'{existing.Id}' is registered with the database '{existing.Database}'; its database cannot change. Nothing was changed.");
        }

        if (registry.Apps.Any(other => other != existing && DockerAppAccount.Of(other).Uid == account.Uid))
        {
            throw new AtriumToolException(AtriumExitCode.Error, $"The uid {account.Uid} belongs to another app; nothing was changed.");
        }
    }

    private string? KeptPassword(NpgsqlConnectionStringBuilder? connection)
    {
        if (connection?.Password is not { } password || !GeneratedPassword().IsMatch(password))
        {
            return null;
        }

        redactor.Register(password);
        return password;
    }

    private Dictionary<string, string> Values(int port, DatabaseName database, string role, string password)
    {
        var connectionString = new NpgsqlConnectionStringBuilder
        {
            Host = postgresHost,
            Port = port,
            Database = database.Value,
            Username = role,
            Password = password,
            RequireAuth = DockerSettings.ScramOnly,
        }.ConnectionString;
        redactor.Register(connectionString);
        return new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [SecretNames.ConnectionString] = connectionString,
            [SecretNames.RegistryPath] = layout.RegistryFile,
        };
    }

    private AppEntry Entry(RegisterAppOptions options, DatabaseName database, UnixAccount account, string target, AppEntry? existing, AtriumRegistry registry) => new(
        Id: options.App.Value,
        Instance: null,
        AppVersion: options.AppVersion ?? existing?.AppVersion ?? AtriumDefaults.UnknownVersion,
        Database: database.Value,
        Role: options.App.Value,
        ServiceName: options.ServiceName,
        ServiceAccount: account.ToString(),
        SttClient: options.App.Value,
        Models: existing?.Models ?? [],
        RegisteredAt: existing?.RegisteredAt ?? time.GetUtcNow(),
        AtriumMinVersion: options.AtriumMinVersion ?? existing?.AtriumMinVersion ?? registry.AtriumVersion,
        CredentialsDir: target);

    [GeneratedRegex(@"^[A-Za-z0-9_-]{32,128}\z", RegexOptions.CultureInvariant)]
    private static partial Regex GeneratedPassword();
}

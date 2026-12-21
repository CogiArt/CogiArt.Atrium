// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Globalization;
using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Ensure;
using Atrium.Tool.Locking;
using Atrium.Tool.Logging;
using Atrium.Tool.Paths;
using Atrium.Tool.Postgres;
using Atrium.Tool.Registry;
using Atrium.Tool.Secrets;
using Microsoft.Extensions.Logging;

namespace Atrium.Tool.Platform.Docker;

/// <summary>
/// <c>atrium ensure</c> in the provisioning job of the Docker flavour: waits for the PostgreSQL container, creates the backup role with a
/// password kept in the admin volume, and writes the registry into the registry volume. The cluster, the services and the speech
/// service belong to their own containers, so none of them is touched here.
/// </summary>
/// <param name="layout">Docker layout.</param>
/// <param name="atriumVersion">Version of this tool.</param>
/// <param name="adminFactory">Connects to the PostgreSQL container as the superuser.</param>
/// <param name="provisioningLock">Serialises provisioning runs.</param>
/// <param name="store">The registry.</param>
/// <param name="postgresPort">Port of the PostgreSQL container on the compose network.</param>
/// <param name="redactor">Receives every secret before it can reach a log.</param>
/// <param name="logger">Progress log.</param>
public sealed class DockerEnsureService(
    AtriumLayout layout,
    string atriumVersion,
    Func<IPostgresAdmin> adminFactory,
    IProvisioningLock provisioningLock,
    IRegistryStore store,
    int postgresPort,
    SecretRedactor redactor,
    ILogger<DockerEnsureService> logger)
{
    private const int MinimumPasswordLength = 32;
    private static readonly TimeSpan HealthTimeout = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan HealthInterval = TimeSpan.FromSeconds(1);

    public async Task<EnsureOutcome> RunAsync(CancellationToken cancellationToken)
    {
        using var held = provisioningLock.Acquire(TimeSpan.FromMinutes(AtriumDefaults.LockWaitMinutes));
        var registry = store.Read();
        var previous = registry is { Removed: false } ? registry : null;
        Directory.CreateDirectory(layout.Root);
        Directory.CreateDirectory(layout.Admin);

        var admin = adminFactory();
        await PostgresHealth.WaitUntilHealthyAsync(admin, HealthTimeout, HealthInterval, cancellationToken).ConfigureAwait(false);
        var version = await ServerVersionAsync(admin, cancellationToken).ConfigureAwait(false);
        if (!version.StartsWith(AtriumDefaults.PostgresMajor.ToString(CultureInfo.InvariantCulture) + ".", StringComparison.Ordinal))
        {
            throw new AtriumToolException(
                AtriumExitCode.Error,
                $"The PostgreSQL container runs {version}; this Atrium needs major {AtriumDefaults.PostgresMajor}. Nothing was changed.");
        }

        await admin.ExecuteAsync(BackupRoleSql.Create, cancellationToken).ConfigureAwait(false);
        await admin.ExecuteAsync(BackupRoleSql.GrantReadAll, cancellationToken).ConfigureAwait(false);
        await admin.ExecuteAsync(BackupRoleSql.EnableLogin(ScramVerifier.Create(BackupPassword())), cancellationToken).ConfigureAwait(false);

        store.Write(Next(previous ?? registry, version));
        logger.LogInformation("Atrium {Version} ensured for Docker; PostgreSQL {Postgres}.", atriumVersion, version);
        return previous is null ? EnsureOutcome.Installed : EnsureOutcome.Repaired;
    }

    private static async Task<string> ServerVersionAsync(IPostgresAdmin admin, CancellationToken cancellationToken)
    {
        var text = Convert.ToString(await admin.ScalarAsync(DockerSettings.ServerVersionSql, cancellationToken).ConfigureAwait(false), CultureInfo.InvariantCulture) ?? string.Empty;
        return text.Split(' ')[0];
    }

    private string BackupPassword()
    {
        var path = Path.Combine(layout.Admin, AtriumPaths.PgBackupFile);
        if (File.Exists(path) && SecretFile.Read(path) is { Length: >= MinimumPasswordLength } existing)
        {
            redactor.Register(existing);
            return existing;
        }

        var created = PasswordGenerator.New(redactor);
        SecretFile.Write(path, created);
        return created;
    }

    private AtriumRegistry Next(AtriumRegistry? previous, string postgresVersion)
    {
        var postgres = new PostgresSection(
            AtriumDefaults.PostgresMajor, postgresVersion, postgresPort, DockerSettings.PostgresDataFolder, previous?.Postgres.FallbackClusters ?? [], null, previous?.Postgres.PendingMajor);
        var backup = previous?.Backup
            ?? new BackupSection(layout.BackupsRoot, AtriumDefaults.BackupRetentionDays, new RecoveryKeyInfo(RecoveryKeyState.Missing));
        return new AtriumRegistry(
            AtriumDefaults.RegistrySchemaVersion,
            atriumVersion,
            previous?.InstallId ?? Guid.NewGuid(),
            postgres,
            previous?.Stt,
            previous?.Apps ?? [],
            previous?.Retained ?? [],
            backup);
    }
}

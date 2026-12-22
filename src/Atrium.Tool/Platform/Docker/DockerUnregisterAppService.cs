// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Globalization;
using Atrium.Tool.Apps;
using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Locking;
using Atrium.Tool.Logging;
using Atrium.Tool.Postgres;
using Atrium.Tool.Registry;
using Microsoft.Extensions.Logging;

namespace Atrium.Tool.Platform.Docker;

/// <summary>
/// <c>atrium unregister-app</c> in the Docker flavour, keeping the data: the connection string in the app's secrets volume is deleted
/// if that volume is mounted where it was at registration, the role loses LOGIN, its sessions end, the registry moves the entry to
/// <c>retained</c> and the database is renamed to <c>&lt;db&gt;_retained_&lt;yyyymmdd&gt;</c>. pg_hba.conf belongs to the container and
/// is not touched, no backup is taken (there is no backup job yet) and Atrium stays when the last app is gone. An app without a
/// database gets no retained entry, unless a retained database of it exists already (a registry older than the data); then the newest
/// one is recorded, so <c>register-app</c> attaches it again. A second run for an unregistered app succeeds, finishes a rename that a crash left undone and drops
/// a retained entry whose databases are both gone.
/// </summary>
/// <param name="provisioningLock">Serialises provisioning runs.</param>
/// <param name="store">The registry.</param>
/// <param name="adminFactory">Connects to the PostgreSQL container as the superuser on a port.</param>
/// <param name="secrets">The app's secrets volume.</param>
/// <param name="redactor">Receives every secret before it can reach a log.</param>
/// <param name="time">Clock for the retained name and date.</param>
/// <param name="logger">Progress log.</param>
public sealed class DockerUnregisterAppService(
    IProvisioningLock provisioningLock,
    IRegistryStore store,
    Func<int, IPostgresAdmin> adminFactory,
    DockerSecretsWriter secrets,
    SecretRedactor redactor,
    TimeProvider time,
    ILogger<DockerUnregisterAppService> logger)
{
    public async Task RunAsync(AppId app, CancellationToken cancellationToken)
    {
        using var held = provisioningLock.Acquire(TimeSpan.FromMinutes(AtriumDefaults.LockWaitMinutes));
        var registry = store.Read();
        RegistryGuard.RefuseIfReadFromBackup(store);
        if (registry is null || registry.Removed)
        {
            throw new AtriumToolException(AtriumExitCode.Error, "Atrium is not installed here; run the atrium-provision job (ensure) first. Nothing was changed.");
        }

        var existing = registry.Apps.FirstOrDefault(entry => string.Equals(entry.Id, app.Value, StringComparison.Ordinal));
        var retained = registry.Retained.Where(entry => string.Equals(entry.App, app.Value, StringComparison.Ordinal)).MaxBy(entry => entry.Since);
        if (existing is null && retained is null)
        {
            throw new AtriumToolException(AtriumExitCode.Error, $"'{app.Value}' is not registered with Atrium. Nothing was changed.");
        }

        var admin = adminFactory(registry.Postgres.Port);
        await PostgresHealth.WaitUntilHealthyAsync(admin, DockerSettings.HealthTimeout, DockerSettings.HealthInterval, cancellationToken).ConfigureAwait(false);
        if (existing is null)
        {
            await FinishAsync(admin, registry, retained!, cancellationToken).ConfigureAwait(false);
            return;
        }

        await RetainAsync(admin, registry, app, existing, cancellationToken).ConfigureAwait(false);
    }

    private async Task RetainAsync(IPostgresAdmin admin, AtriumRegistry registry, AppId app, AppEntry existing, CancellationToken cancellationToken)
    {
        var database = DatabaseName.Parse(existing.Database);
        var retainedName = database.Retained(DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime));
        var owner = await OwnerAsync(admin, database.Value, cancellationToken).ConfigureAwait(false);
        if (owner is not null && !string.Equals(owner, existing.Role, StringComparison.Ordinal))
        {
            throw new AtriumToolException(AtriumExitCode.Error, $"The database {database} belongs to {owner}, not to {existing.Role}. Nothing was changed.");
        }

        if (owner is not null && await OwnerAsync(admin, retainedName, cancellationToken).ConfigureAwait(false) is not null)
        {
            throw new AtriumToolException(AtriumExitCode.Error, $"A database '{retainedName}' exists already; unregister again tomorrow. Nothing was changed.");
        }

        DeleteConnectionString(registry, app, existing);
        await CloseLoginAsync(admin, existing.Role, database.Value, cancellationToken).ConfigureAwait(false);
        var apps = registry.Apps.Where(entry => entry != existing).ToList();
        var kept = owner is not null ? retainedName : await NewestRetainedAsync(admin, database, existing.Role, cancellationToken).ConfigureAwait(false);
        store.Write(registry with
        {
            Apps = apps,
            Retained = kept is null ? registry.Retained : registry.Retained.Append(new RetainedEntry(existing.Id, kept, existing.Role, time.GetUtcNow())).ToList(),
        });
        if (owner is not null)
        {
            await RenameAsync(admin, database.Value, retainedName, cancellationToken).ConfigureAwait(false);
        }

        if (kept is null)
        {
            logger.LogInformation("Unregistered app {App}; it had no database, so no data is kept.", app.Value);
            return;
        }

        logger.LogInformation("Unregistered app {App}; data kept as {Database}.", app.Value, kept);
    }

    private static async Task<string?> NewestRetainedAsync(IPostgresAdmin admin, DatabaseName database, string role, CancellationToken cancellationToken) =>
        (await admin.FirstColumnAsync(AppSqlBuilder.RetainedDatabases(database.Value, role), cancellationToken).ConfigureAwait(false))
            .Order(StringComparer.Ordinal)
            .LastOrDefault();

    private async Task FinishAsync(IPostgresAdmin admin, AtriumRegistry registry, RetainedEntry retained, CancellationToken cancellationToken)
    {
        if (DatabaseName.TryLiveOf(retained.Database, out var live)
            && !registry.Apps.Any(entry => string.Equals(entry.Database, live.Value, StringComparison.Ordinal) || string.Equals(entry.Role, retained.Role, StringComparison.Ordinal))
            && await OwnerAsync(admin, retained.Database, cancellationToken).ConfigureAwait(false) is null)
        {
            var owner = await OwnerAsync(admin, live.Value, cancellationToken).ConfigureAwait(false);
            if (owner is null)
            {
                store.Write(registry with { Retained = registry.Retained.Where(entry => entry != retained).ToList() });
                logger.LogInformation(
                    "App {App} is already unregistered; neither {Retained} nor {Database} exists, so its retained entry was removed.", retained.App, retained.Database, live.Value);
                return;
            }

            if (string.Equals(owner, retained.Role, StringComparison.Ordinal))
            {
                await CloseLoginAsync(admin, retained.Role, live.Value, cancellationToken).ConfigureAwait(false);
                await RenameAsync(admin, live.Value, retained.Database, cancellationToken).ConfigureAwait(false);
            }
        }

        logger.LogInformation("App {App} is already unregistered; its data is kept as {Database}.", retained.App, retained.Database);
    }

    private void DeleteConnectionString(AtriumRegistry registry, AppId app, AppEntry existing)
    {
        if (existing.CredentialsDir is not { } target || !secrets.IsMounted(target))
        {
            logger.LogInformation(
                "The secrets volume of {App} is not mounted at '{Target}'; its connection string stays there and no longer works.", app.Value, existing.CredentialsDir);
            return;
        }

        secrets.Validate(target, app, registry.Apps);
        using var claim = secrets.Claim(Path.GetFullPath(target), DockerAppAccount.Of(existing));
        var connection = secrets.ReadConnection(target);
        if (connection?.Password is { Length: > 0 } password)
        {
            redactor.Register(password);
        }

        if (connection?.Username is { Length: > 0 } owner && !string.Equals(owner, existing.Role, StringComparison.Ordinal))
        {
            throw new AtriumToolException(AtriumExitCode.Error, $"'{target}' holds the secrets of another app. Nothing was changed.");
        }

        if (!secrets.HasConnectionString(target))
        {
            logger.LogInformation("The secrets volume of {App} holds no connection string.", app.Value);
            return;
        }

        secrets.DeleteConnectionString(target);
        logger.LogInformation("Connection string deleted from the secrets volume of {App}.", app.Value);
    }

    private static async Task CloseLoginAsync(IPostgresAdmin admin, string role, string database, CancellationToken cancellationToken)
    {
        if (Convert.ToInt64(await admin.ScalarAsync(AppSqlBuilder.RoleExists(role), cancellationToken).ConfigureAwait(false), CultureInfo.InvariantCulture) > 0)
        {
            await admin.ExecuteAsync(AppSqlBuilder.NoLogin(role), cancellationToken).ConfigureAwait(false);
        }

        await admin.ExecuteAsync(AppSqlBuilder.TerminateSessionsOfRole(role), cancellationToken).ConfigureAwait(false);
        await admin.ExecuteAsync(AppSqlBuilder.TerminateSessions(database), cancellationToken).ConfigureAwait(false);
    }

    private static async Task RenameAsync(IPostgresAdmin admin, string from, string to, CancellationToken cancellationToken)
    {
        await admin.ExecuteAsync(AppSqlBuilder.TerminateSessions(from), cancellationToken).ConfigureAwait(false);
        await admin.ExecuteAsync(AppSqlBuilder.RenameDatabase(from, to), cancellationToken).ConfigureAwait(false);
    }

    private static async Task<string?> OwnerAsync(IPostgresAdmin admin, string database, CancellationToken cancellationToken) =>
        await admin.ScalarAsync(AppSqlBuilder.DatabaseOwner(database), cancellationToken).ConfigureAwait(false) as string;
}

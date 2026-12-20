// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Globalization;
using Atrium.Tool.Apps;
using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Locking;
using Atrium.Tool.Postgres;
using Atrium.Tool.Registry;
using Atrium.Tool.Speech;
using Microsoft.Extensions.Logging;

namespace Atrium.Tool.Platform.Linux;

/// <summary>
/// <c>atrium unregister-app</c> on Debian/Ubuntu. Without <c>--delete-data</c> the database is renamed to a retained name and the role
/// can no longer log in; with it the database, the retained copies and the role are dropped. Either way the app's peer line and
/// environment file go away and the other apps keep running. A backup is taken first when data is deleted; backup files stay.
/// </summary>
/// <param name="provisioningLock">Serialises provisioning runs.</param>
/// <param name="store">The registry.</param>
/// <param name="adminFactory">Connects to the cluster as postgres through the socket.</param>
/// <param name="provisioner">Rewrites pg_hba.conf and pg_ident.conf.</param>
/// <param name="speechClients">The speech client key file; the app's line is removed.</param>
/// <param name="time">Clock for the retained name.</param>
/// <param name="logger">Progress log.</param>
/// <param name="preDeleteBackup">Takes the last backup of an app before its data is deleted.</param>
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class LinuxUnregisterAppService(
    IProvisioningLock provisioningLock,
    IRegistryStore store,
    Func<int, IPostgresAdmin> adminFactory,
    LinuxClusterProvisioner provisioner,
    SpeechClientFile speechClients,
    TimeProvider time,
    ILogger<LinuxUnregisterAppService> logger,
    Func<AtriumRegistry, AppId, CancellationToken, Task>? preDeleteBackup = null)
{
    private const string ReloadSql = "SELECT pg_catalog.pg_reload_conf()";

    public async Task RunAsync(AppId app, bool deleteData, CancellationToken cancellationToken)
    {
        using var held = provisioningLock.Acquire(TimeSpan.FromMinutes(AtriumDefaults.LockWaitMinutes));
        var registry = store.Read();
        if (registry is null || registry.Removed)
        {
            throw new AtriumToolException(AtriumExitCode.Error, "Atrium is not installed on this computer. Nothing was changed.");
        }

        var existing = registry.Apps.FirstOrDefault(entry => string.Equals(entry.Id, app.Value, StringComparison.Ordinal))
            ?? throw new AtriumToolException(AtriumExitCode.Error, $"'{app.Value}' is not registered with Atrium. Nothing was changed.");
        if (deleteData && preDeleteBackup is not null)
        {
            await preDeleteBackup(registry, app, cancellationToken).ConfigureAwait(false);
        }

        var admin = adminFactory(registry.Postgres.Port);
        var remaining = registry.Apps.Where(entry => entry != existing).ToList();
        var database = DatabaseName.Parse(existing.Database);
        if (Convert.ToInt64(await admin.ScalarAsync(AppSqlBuilder.RoleExists(existing.Role), cancellationToken).ConfigureAwait(false), CultureInfo.InvariantCulture) > 0)
        {
            await admin.ExecuteAsync(AppSqlBuilder.NoLogin(existing.Role), cancellationToken).ConfigureAwait(false);
        }

        provisioner.WriteAccessFiles(remaining.Select(entry => (entry.ServiceAccount, entry.Role, entry.Database)).ToList());
        await admin.ExecuteAsync(ReloadSql, cancellationToken).ConfigureAwait(false);
        await admin.ExecuteAsync(AppSqlBuilder.TerminateSessions(database.Value), cancellationToken).ConfigureAwait(false);
        var next = deleteData
            ? await DeleteAsync(admin, registry, existing, remaining, database, cancellationToken).ConfigureAwait(false)
            : await RetainAsync(admin, registry, existing, remaining, database, cancellationToken).ConfigureAwait(false);
        DeleteEnvironmentFile(existing);
        speechClients.Remove(existing.Id);
        logger.LogInformation("Unregistered app {App}; data {Data}.", app.Value, deleteData ? "deleted" : "kept");
    }

    private async Task<AtriumRegistry> RetainAsync(
        IPostgresAdmin admin, AtriumRegistry registry, AppEntry existing, List<AppEntry> remaining, DatabaseName database, CancellationToken cancellationToken)
    {
        var retainedName = database.Retained(DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime));
        if (await admin.ScalarAsync(AppSqlBuilder.DatabaseOwner(retainedName), cancellationToken).ConfigureAwait(false) is not null)
        {
            throw new AtriumToolException(AtriumExitCode.Error, $"A database '{retainedName}' exists already; unregister again tomorrow or delete the data. Nothing was changed.");
        }

        var next = registry with
        {
            Apps = remaining,
            Retained = registry.Retained.Append(new RetainedEntry(existing.Id, retainedName, existing.Role, time.GetUtcNow())).ToList(),
        };
        store.Write(next);
        if (await admin.ScalarAsync(AppSqlBuilder.DatabaseOwner(database.Value), cancellationToken).ConfigureAwait(false) is not null)
        {
            await admin.ExecuteAsync(AppSqlBuilder.RenameDatabase(database.Value, retainedName), cancellationToken).ConfigureAwait(false);
        }

        return next;
    }

    private async Task<AtriumRegistry> DeleteAsync(
        IPostgresAdmin admin, AtriumRegistry registry, AppEntry existing, List<AppEntry> remaining, DatabaseName database, CancellationToken cancellationToken)
    {
        var foreign = remaining.Select(entry => entry.Database).ToHashSet(StringComparer.Ordinal);
        var retained = registry.Retained.Where(entry => string.Equals(entry.App, existing.Id, StringComparison.Ordinal)).ToList();
        var bad = retained.FirstOrDefault(entry => !DatabaseName.TryLiveOf(entry.Database, out var live)
            || !string.Equals(entry.Role, existing.Role, StringComparison.Ordinal)
            || foreign.Contains(live.Value));
        if (bad is not null)
        {
            throw new AtriumToolException(AtriumExitCode.Error, $"The retained entry names '{bad.Database}', which is not a retained database of this app. Nothing was changed.");
        }

        foreach (var name in retained.Select(entry => entry.Database).Append(database.Value))
        {
            await admin.ExecuteAsync(AppSqlBuilder.DropDatabase(name), cancellationToken).ConfigureAwait(false);
        }

        await PreRestoreDatabases.DropAsync(admin, database, existing.Role, cancellationToken).ConfigureAwait(false);
        await admin.ExecuteAsync(AppSqlBuilder.DropRole(existing.Role), cancellationToken).ConfigureAwait(false);
        var next = registry with { Apps = remaining, Retained = registry.Retained.Where(entry => !retained.Contains(entry)).ToList() };
        store.Write(next);
        return next;
    }

    private static void DeleteEnvironmentFile(AppEntry existing)
    {
        if (existing.CredentialsDir is { } file && Path.IsPathFullyQualified(file))
        {
            File.Delete(file);
        }
    }
}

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
using Atrium.Tool.Speech;
using Microsoft.Extensions.Logging;

namespace Atrium.Tool.Apps;

/// <summary>
/// <c>atrium unregister-app</c> (spec §8.7), under the provisioning lock. Keep data (default): the role loses LOGIN, its pg_hba lines go
/// and its sessions end, then the registry moves the entry to <c>retained</c> before the database is renamed to
/// <c>&lt;db&gt;_retained_&lt;yyyymmdd&gt;</c>, so a crash in between leaves a retained entry that register-app re-attaches. Delete data:
/// the live and every retained database of the app and its role are dropped before the registry forgets them, so a repeat run finishes
/// the job; for an app with only retained entries this clears them, including a database a crash left under the live name. A retained
/// entry must name this app's role and a database that no other registered app uses, so a changed registry cannot reach another app. Both delete the app's connection string and keep its backup key and
/// backups for the retention. Before anything changes, an app that is still registered gets a <c>pre-delete</c> backup (a retained database has no pg_hba line for the backup role, so this is the last chance); if that backup fails nothing is unregistered. When no app is left, Atrium itself is removed with its data kept.
/// </summary>
/// <param name="layout">Folders of this installation.</param>
/// <param name="provisioningLock">Serialises all provisioning on this machine.</param>
/// <param name="store">The registry.</param>
/// <param name="adminFactory">Superuser connection for a port and password.</param>
/// <param name="secrets">Deletes the app's connection string.</param>
/// <param name="acl">Keeps the speech client file's ACL when an app's line is dropped.</param>
/// <param name="remove">Removes Atrium when the last app is gone.</param>
/// <param name="redactor">Receives every secret before it can reach a log.</param>
/// <param name="time">Clock for the retained name and date.</param>
/// <param name="logger">Progress log.</param>
/// <param name="preDeleteBackup">Takes a pre-delete backup of the live app before anything is changed; a failure stops the unregister. Null skips it (tests).</param>
public sealed class UnregisterAppService(
    AtriumLayout layout,
    IProvisioningLock provisioningLock,
    IRegistryStore store,
    Func<int, string, IPostgresAdmin> adminFactory,
    SecretsWriter secrets,
    IAclWriter acl,
    RemoveService remove,
    SecretRedactor redactor,
    TimeProvider time,
    ILogger<UnregisterAppService> logger,
    Func<AtriumRegistry, AppId, CancellationToken, Task>? preDeleteBackup = null)
{
    public async Task RunAsync(AppId app, bool deleteData, CancellationToken cancellationToken)
    {
        using var held = provisioningLock.Acquire(TimeSpan.FromMinutes(AtriumDefaults.LockWaitMinutes));
        var registry = store.Read();
        RegistryGuard.RefuseIfReadFromBackup(store);
        if (registry is null || registry.Removed)
        {
            throw new AtriumToolException(
                AtriumExitCode.Error,
                "Atrium is not installed on this computer; to delete kept databases run atrium ensure first. Nothing was changed.");
        }

        var existing = registry.Apps.FirstOrDefault(entry => string.Equals(entry.Id, app.Value, StringComparison.Ordinal));
        var retained = registry.Retained.Where(entry => string.Equals(entry.App, app.Value, StringComparison.Ordinal)).ToList();
        if (existing is null && !(deleteData && retained.Count > 0))
        {
            throw new AtriumToolException(AtriumExitCode.Error, $"'{app.Value}' is not registered with Atrium. Nothing was changed.");
        }

        var foreignDatabases = registry.Apps.Where(entry => entry != existing).Select(entry => entry.Database).ToHashSet(StringComparer.Ordinal);
        var badRetained = retained.FirstOrDefault(entry => !DatabaseName.TryLiveOf(entry.Database, out var live)
            || !string.Equals(entry.Role, app.Value, StringComparison.Ordinal)
            || foreignDatabases.Contains(live.Value));
        if (deleteData && badRetained is not null)
        {
            throw new AtriumToolException(AtriumExitCode.Error, $"The retained entry names '{badRetained.Database}', which is not a retained database of this app. Nothing was changed.");
        }

        if (existing is not null && preDeleteBackup is not null)
        {
            await preDeleteBackup(registry, app, cancellationToken).ConfigureAwait(false);
        }

        var password = SecretFile.Read(Path.Combine(layout.Admin, AtriumPaths.PgSuperuserFile));
        redactor.Register(password);
        var admin = adminFactory(registry.Postgres.Port, password);
        var remaining = registry.Apps.Where(entry => entry != existing).ToList();
        var next = deleteData
            ? await DeleteAsync(admin, registry, existing, retained, remaining, cancellationToken).ConfigureAwait(false)
            : await RetainAsync(admin, registry, existing!, remaining, cancellationToken).ConfigureAwait(false);
        logger.LogInformation("Unregistered app {App}; data {Data}.", app.Value, deleteData ? "deleted" : "kept");
        if (remaining.Count == 0 && existing is not null)
        {
            remove.RemoveLockHeld(next, deleteData: false);
        }
    }

    private async Task<AtriumRegistry> RetainAsync(IPostgresAdmin admin, AtriumRegistry registry, AppEntry existing, List<AppEntry> remaining, CancellationToken cancellationToken)
    {
        var database = DatabaseName.Parse(existing.Database);
        var retainedName = database.Retained(DateOnly.FromDateTime(time.GetUtcNow().UtcDateTime));
        if (await admin.ScalarAsync(AppSqlBuilder.DatabaseOwner(retainedName), cancellationToken).ConfigureAwait(false) is not null)
        {
            throw new AtriumToolException(AtriumExitCode.Error, $"A database '{retainedName}' exists already; unregister again tomorrow or delete the data. Nothing was changed.");
        }

        await CloseAccessAsync(admin, registry, existing.Role, remaining, cancellationToken).ConfigureAwait(false);
        await admin.ExecuteAsync(AppSqlBuilder.TerminateSessions(database.Value), cancellationToken).ConfigureAwait(false);
        var next = registry with
        {
            Apps = remaining,
            Retained = registry.Retained.Append(new RetainedEntry(existing.Id, retainedName, existing.Role, time.GetUtcNow())).ToList(),
        };
        store.Write(next);
        if (await admin.ScalarAsync(AppSqlBuilder.DatabaseOwner(database.Value), cancellationToken).ConfigureAwait(false) is not null)
        {
            await admin.ExecuteAsync(AppSqlBuilder.TerminateSessions(database.Value), cancellationToken).ConfigureAwait(false);
            await admin.ExecuteAsync(AppSqlBuilder.RenameDatabase(database.Value, retainedName), cancellationToken).ConfigureAwait(false);
        }

        DeleteConnectionString(existing);
        return next;
    }

    private async Task<AtriumRegistry> DeleteAsync(
        IPostgresAdmin admin, AtriumRegistry registry, AppEntry? existing, List<RetainedEntry> retained, List<AppEntry> remaining, CancellationToken cancellationToken)
    {
        var roles = retained.Select(entry => entry.Role).Append(existing?.Role).OfType<string>().Distinct(StringComparer.Ordinal).ToList();
        foreach (var role in roles)
        {
            await CloseAccessAsync(admin, registry, role, remaining, cancellationToken).ConfigureAwait(false);
        }

        foreach (var database in retained.Select(entry => entry.Database).Append(existing is null ? null : DatabaseName.Parse(existing.Database).Value).OfType<string>())
        {
            await admin.ExecuteAsync(AppSqlBuilder.DropDatabase(database), cancellationToken).ConfigureAwait(false);
        }

        foreach (var entry in retained)
        {
            DatabaseName.TryLiveOf(entry.Database, out var live);
            var owner = await admin.ScalarAsync(AppSqlBuilder.DatabaseOwner(live.Value), cancellationToken).ConfigureAwait(false) as string;
            if (string.Equals(owner, entry.Role, StringComparison.Ordinal))
            {
                await admin.ExecuteAsync(AppSqlBuilder.DropDatabase(live.Value), cancellationToken).ConfigureAwait(false);
            }
        }

        if (existing is not null)
        {
            await PreRestoreDatabases.DropAsync(admin, DatabaseName.Parse(existing.Database), existing.Role, cancellationToken).ConfigureAwait(false);
        }

        foreach (var role in roles)
        {
            await admin.ExecuteAsync(AppSqlBuilder.DropRole(role), cancellationToken).ConfigureAwait(false);
        }

        if (existing is not null)
        {
            DeleteConnectionString(existing);
        }

        var next = registry with { Apps = remaining, Retained = registry.Retained.Where(entry => !retained.Contains(entry)).ToList() };
        store.Write(next);
        return next;
    }

    private async Task CloseAccessAsync(IPostgresAdmin admin, AtriumRegistry registry, string role, List<AppEntry> remaining, CancellationToken cancellationToken)
    {
        if (Convert.ToInt64(await admin.ScalarAsync(AppSqlBuilder.RoleExists(role), cancellationToken).ConfigureAwait(false), CultureInfo.InvariantCulture) > 0)
        {
            await admin.ExecuteAsync(AppSqlBuilder.NoLogin(role), cancellationToken).ConfigureAwait(false);
        }

        await new AppProvisioner(admin, redactor).ApplyAccessAsync(
            registry.Postgres.DataDir,
            remaining.Select(other => new AppDatabase(DatabaseName.Parse(other.Database), other.Role)).ToList(),
            cancellationToken).ConfigureAwait(false);
    }

    private void DeleteConnectionString(AppEntry existing)
    {
        new SpeechClientFile(layout, acl).Remove(existing.Id);
        if (existing.CredentialsDir is { } target && Directory.Exists(target) && secrets.HasConnectionString(target))
        {
            PathGuard.EnsureNoReparsePoint(target);
            secrets.DeleteConnectionString(target);
        }
    }
}

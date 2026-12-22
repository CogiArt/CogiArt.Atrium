// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Globalization;
using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Logging;
using Atrium.Tool.Postgres;

namespace Atrium.Tool.Apps;

/// <summary>
/// Gives an app its own restricted login role and its own database (owner = that role, nothing for PUBLIC), idempotently: an
/// existing role is restricted again, its settings reset, and keeps its password unless a new one is asked for (callers ask for one
/// whenever the app is not registered yet, so a role created by someone else never keeps a password Atrium did not set). Refused
/// before anything changes: a database of the same name owned by another role, or an existing role that is a member of any role
/// (a membership would undo the restriction through SET ROLE). Renders the whole pg_hba.conf from the registered apps, lets
/// PostgreSQL check it and reload it, and restores the previous file on any failure.
/// </summary>
/// <param name="admin">Superuser connection to the Atrium cluster.</param>
/// <param name="redactor">Receives every generated password before it can reach a log.</param>
/// <param name="grantBackupRole">Grants CONNECT to atrium_backup; false on a developer server, which has no such role.</param>
public sealed class AppProvisioner(IPostgresAdmin admin, SecretRedactor redactor, bool grantBackupRole = true)
{
    private const string ReloadSql = "SELECT pg_catalog.pg_reload_conf()";
    private const string HbaErrorsSql = "SELECT count(*) FROM pg_catalog.pg_hba_file_rules WHERE error IS NOT NULL";

    /// <summary>
    /// Reads whether the app's database and role exist and throws the refusals of this class; changes nothing.
    /// </summary>
    public async Task<(bool DatabaseExists, bool RoleExists)> InspectAsync(AppId app, DatabaseName database, CancellationToken cancellationToken)
    {
        var role = app.Value;
        var owner = await admin.ScalarAsync(AppSqlBuilder.DatabaseOwner(database.Value), cancellationToken).ConfigureAwait(false) as string;
        if (owner is not null && !string.Equals(owner, role, StringComparison.Ordinal))
        {
            throw new AtriumToolException(
                AtriumExitCode.Error, $"The database {database} already exists and belongs to {owner}; nothing was changed for the app {app}.");
        }

        var roleExists = await CountAsync(AppSqlBuilder.RoleExists(role), cancellationToken).ConfigureAwait(false) > 0;
        if (roleExists && await CountAsync(AppSqlBuilder.RoleMemberships(role), cancellationToken).ConfigureAwait(false) > 0)
        {
            throw new AtriumToolException(
                AtriumExitCode.Error, $"The role {role} already exists and is a member of other roles; nothing was changed for the app {app}.");
        }

        return (owner is not null, roleExists);
    }

    public async Task<AppCredentials> EnsureAsync(AppId app, DatabaseName database, bool newPassword, CancellationToken cancellationToken)
    {
        var role = app.Value;
        var (databaseExists, roleExists) = await InspectAsync(app, database, cancellationToken).ConfigureAwait(false);
        var password = roleExists
            ? await RestrictExistingRoleAsync(role, newPassword, cancellationToken).ConfigureAwait(false)
            : await CreateRoleAsync(role, cancellationToken).ConfigureAwait(false);
        if (!databaseExists)
        {
            await admin.ExecuteAsync(AppSqlBuilder.CreateDatabase(database.Value, role), cancellationToken).ConfigureAwait(false);
        }

        foreach (var sql in AppSqlBuilder.Privileges(database.Value, role, grantBackupRole))
        {
            await admin.ExecuteAsync(sql, cancellationToken).ConfigureAwait(false);
        }

        return new AppCredentials(role, database, password);
    }

    public async Task ApplyAccessAsync(string dataDir, IEnumerable<AppDatabase> apps, CancellationToken cancellationToken, IEnumerable<HbaEntry>? extra = null)
    {
        var previous = HbaFile.Read(dataDir);
        HbaFile.Write(dataDir, apps.SelectMany(app => new[]
        {
            new HbaEntry(app.Database.Value, app.Role),
            new HbaEntry(app.Database.Value, AtriumNames.BackupRole),
        }).Concat(extra ?? []));
        try
        {
            var errors = await CountAsync(HbaErrorsSql, cancellationToken).ConfigureAwait(false);
            if (errors != 0)
            {
                throw new AtriumToolException(AtriumExitCode.Error, $"PostgreSQL rejected the new {HbaFile.FileName} ({errors} errors); the previous file was restored.");
            }

            if (await admin.ScalarAsync(ReloadSql, cancellationToken).ConfigureAwait(false) is not true)
            {
                throw new AtriumToolException(AtriumExitCode.Error, $"PostgreSQL did not reload its configuration; the previous {HbaFile.FileName} was restored.");
            }
        }
        catch
        {
            HbaFile.Restore(dataDir, previous);
            throw;
        }
    }

    private async Task<string> CreateRoleAsync(string role, CancellationToken cancellationToken)
    {
        var password = PasswordGenerator.New(redactor);
        await admin.ExecuteAsync(AppSqlBuilder.CreateRole(role, ScramVerifier.Create(password)), cancellationToken).ConfigureAwait(false);
        return password;
    }

    private async Task<string?> RestrictExistingRoleAsync(string role, bool newPassword, CancellationToken cancellationToken)
    {
        await admin.ExecuteAsync(AppSqlBuilder.RestrictRole(role), cancellationToken).ConfigureAwait(false);
        await admin.ExecuteAsync(AppSqlBuilder.ResetRoleSettings(role), cancellationToken).ConfigureAwait(false);
        if (!newPassword)
        {
            return null;
        }

        var password = PasswordGenerator.New(redactor);
        await admin.ExecuteAsync(AppSqlBuilder.SetPassword(role, ScramVerifier.Create(password)), cancellationToken).ConfigureAwait(false);
        return password;
    }

    private async Task<long> CountAsync(string sql, CancellationToken cancellationToken) =>
        Convert.ToInt64(await admin.ScalarAsync(sql, cancellationToken).ConfigureAwait(false), CultureInfo.InvariantCulture);
}

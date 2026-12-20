// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Postgres;

namespace Atrium.Tool.Apps;

/// <summary>
/// Drops the safety copies a restore leaves behind (<c>&lt;database&gt;_prerestore_&lt;time&gt;</c>) when the app's data is deleted. Only
/// databases owned by the app's own role are dropped, so a database of someone else with a similar name is never touched.
/// </summary>
public static class PreRestoreDatabases
{
    public static async Task DropAsync(IPostgresAdmin admin, DatabaseName database, string role, CancellationToken cancellationToken)
    {
        foreach (var name in await admin.FirstColumnAsync(AppSqlBuilder.PreRestoreDatabases(database.Value, role), cancellationToken).ConfigureAwait(false))
        {
            await admin.ExecuteAsync(AppSqlBuilder.DropDatabase(name), cancellationToken).ConfigureAwait(false);
        }
    }
}

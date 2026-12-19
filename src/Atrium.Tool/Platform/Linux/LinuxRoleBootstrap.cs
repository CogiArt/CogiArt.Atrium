// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Constants;
using Atrium.Tool.Postgres;

namespace Atrium.Tool.Platform.Linux;

/// <summary>
/// Creates the backup role on the Atrium cluster on Linux: read access to everything (BYPASSRLS, <c>pg_read_all_data</c>) and LOGIN, but
/// no password, because root reaches it only through peer authentication and the map.
/// </summary>
public static class LinuxRoleBootstrap
{
    public static async Task EnsureBackupRoleAsync(IPostgresAdmin admin, CancellationToken cancellationToken)
    {
        await admin.ExecuteAsync(BackupRoleSql.Create, cancellationToken).ConfigureAwait(false);
        await admin.ExecuteAsync(BackupRoleSql.GrantReadAll, cancellationToken).ConfigureAwait(false);
        await admin.ExecuteAsync($"ALTER ROLE {SqlIdentifier.Quoted(AtriumNames.BackupRole)} LOGIN PASSWORD NULL;", cancellationToken).ConfigureAwait(false);
    }
}

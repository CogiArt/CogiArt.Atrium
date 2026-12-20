// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Constants;
using Atrium.Tool.Secrets;
using Atrium.Tool.Paths;
using Atrium.Tool.Postgres;
using Atrium.Tool.Registry;

namespace Atrium.Tool.Restore;

/// <summary>
/// How a restore reaches the cluster. Windows loads the dump as a temporary login role with a password through a temporary pg_hba
/// line; Linux loads it as the postgres superuser over the socket by peer authentication (pg_restore --role=app), so it needs neither
/// a password, a temporary role nor a pg_hba change.
/// </summary>
/// <param name="UsesRestoreRole">True when the dump is loaded as the temporary restore role.</param>
/// <param name="ReadSuperuserPassword">Returns the superuser password, or an empty text when none is used.</param>
/// <param name="RestoreRoleHasPassword">True when the temporary restore role gets a password; false when it connects by peer.</param>
/// <param name="ApplyAccess">Opens (restore database given) or closes (null) access for the restore role; null means the Windows pg_hba path.</param>
public sealed record RestoreMode(
    bool UsesRestoreRole,
    Func<AtriumLayout, string> ReadSuperuserPassword,
    bool RestoreRoleHasPassword = true,
    Func<AtriumRegistry, string?, IPostgresAdmin, CancellationToken, Task>? ApplyAccess = null)
{
    public static RestoreMode Windows { get; } = new(true, layout => SecretFile.Read(Path.Combine(layout.Admin, AtriumPaths.PgSuperuserFile)));

    public static RestoreMode Linux(Func<AtriumRegistry, string?, IPostgresAdmin, CancellationToken, Task> applyAccess) =>
        new(true, _ => string.Empty, RestoreRoleHasPassword: false, applyAccess);
}

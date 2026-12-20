// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Constants;
using Atrium.Tool.Secrets;
using Atrium.Tool.Paths;

namespace Atrium.Tool.Restore;

/// <summary>
/// How a restore reaches the cluster. Windows loads the dump as a temporary login role with a password through a temporary pg_hba
/// line; Linux loads it as the postgres superuser over the socket by peer authentication (pg_restore --role=app), so it needs neither
/// a password, a temporary role nor a pg_hba change.
/// </summary>
/// <param name="UsesRestoreRole">True when the dump is loaded as the temporary restore role.</param>
/// <param name="ReadSuperuserPassword">Returns the superuser password, or an empty text when none is used.</param>
public sealed record RestoreMode(bool UsesRestoreRole, Func<AtriumLayout, string> ReadSuperuserPassword)
{
    public static RestoreMode Windows { get; } = new(true, layout => SecretFile.Read(Path.Combine(layout.Admin, AtriumPaths.PgSuperuserFile)));

    public static RestoreMode Linux { get; } = new(false, _ => string.Empty);
}

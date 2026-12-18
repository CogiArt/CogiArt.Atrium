// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Constants;

namespace Atrium.Tool.Postgres;

/// <summary>
/// SQL that creates the backup role atrium_backup once (no login yet, not superuser, BYPASSRLS so pg_dump can read row-level
/// secured tables) and makes it a member of pg_read_all_data. Its login password follows with the nightly backup (P4).
/// </summary>
public static class BackupRoleSql
{
    public static string Create { get; } =
        $"DO $$ BEGIN IF NOT EXISTS (SELECT FROM pg_catalog.pg_roles WHERE rolname = '{AtriumNames.BackupRole}') THEN "
        + $"CREATE ROLE {SqlIdentifier.Quoted(AtriumNames.BackupRole)} NOLOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE BYPASSRLS; END IF; END $$;";

    public static string GrantReadAll { get; } =
        $"GRANT {AtriumNames.ReadAllDataRole} TO {SqlIdentifier.Quoted(AtriumNames.BackupRole)};";
}

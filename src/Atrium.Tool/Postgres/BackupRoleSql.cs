// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Apps;
using Atrium.Tool.Constants;

namespace Atrium.Tool.Postgres;

/// <summary>
/// SQL that creates the backup role atrium_backup once (not superuser, BYPASSRLS so pg_dump can read row-level secured tables),
/// makes it a member of pg_read_all_data and lets it log in with a random password kept in admin\pg-backup (pg_hba admits it only
/// from loopback and only to the app databases).
/// </summary>
public static class BackupRoleSql
{
    public static string Create { get; } =
        $"DO $$ BEGIN IF NOT EXISTS (SELECT FROM pg_catalog.pg_roles WHERE rolname = '{AtriumNames.BackupRole}') THEN "
        + $"CREATE ROLE {SqlIdentifier.Quoted(AtriumNames.BackupRole)} NOLOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE BYPASSRLS; END IF; END $$;";

    public static string EnableLogin(string verifier) => AppSqlBuilder.SetLoginPassword(AtriumNames.BackupRole, verifier);

    public static string GrantReadAll { get; } =
        $"GRANT {AtriumNames.ReadAllDataRole} TO {SqlIdentifier.Quoted(AtriumNames.BackupRole)};";
}

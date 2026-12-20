// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Apps;
using Atrium.Tool.Constants;
using Atrium.Tool.Postgres;

namespace Atrium.Tool.Restore;

/// <summary>
/// SQL of a restore. Every name is validated and quoted; the counting statements return the same JSON shape the backup wrote, taken
/// as one scalar, so no table name is ever put into SQL by this tool.
/// </summary>
public static class RestoreSql
{
    public const string Tables =
        "SELECT pg_catalog.format('%I.%I', n.nspname, c.relname) FROM pg_catalog.pg_class c JOIN pg_catalog.pg_namespace n ON n.oid OPERATOR(pg_catalog.=) c.relnamespace "
        + "WHERE c.relkind OPERATOR(pg_catalog.=) 'r' AND n.nspname OPERATOR(pg_catalog.<>) 'information_schema' AND pg_catalog.left(n.nspname, 3) OPERATOR(pg_catalog.<>) 'pg_' ORDER BY 1";

    public static string CountOf(string quotedTable) => $"SELECT pg_catalog.count(*) FROM ONLY {quotedTable}";

    public const string LargeObjects = "SELECT pg_catalog.count(*) FROM pg_catalog.pg_largeobject_metadata";

    public static string ResetDatabaseSettings(string database) => $"ALTER DATABASE {SqlIdentifier.Quoted(database)} RESET ALL";

    public static string ReassignOwned(string appRole) => $"REASSIGN OWNED BY {SqlIdentifier.Quoted(AtriumNames.RestoreRole)} TO {SqlIdentifier.Quoted(appRole)}";

    public static string DropDatabase(string database) => $"DROP DATABASE IF EXISTS {SqlIdentifier.Quoted(database)} WITH (FORCE)";

    public static string DropRole { get; } = $"DROP ROLE IF EXISTS {SqlIdentifier.Quoted(AtriumNames.RestoreRole)}";

    public static string CreateRole(string verifier) =>
        $"CREATE ROLE {SqlIdentifier.Quoted(AtriumNames.RestoreRole)} LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION NOBYPASSRLS PASSWORD '{verifier}'";

    public static string CreateRoleWithoutPassword { get; } =
        $"CREATE ROLE {SqlIdentifier.Quoted(AtriumNames.RestoreRole)} LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION NOBYPASSRLS";

    public static string GrantAppRole(string appRole) => $"GRANT {SqlIdentifier.Quoted(appRole)} TO {SqlIdentifier.Quoted(AtriumNames.RestoreRole)}";

    public static string BlockConnections(string database) => $"ALTER DATABASE {SqlIdentifier.Quoted(database)} ALLOW_CONNECTIONS false";

    public static string AllowConnections(string database) => $"ALTER DATABASE {SqlIdentifier.Quoted(database)} ALLOW_CONNECTIONS true";

    public static string TerminateConnections(string database) =>
        $"SELECT count(pg_terminate_backend(pid)) FROM pg_stat_activity WHERE datname = '{DatabaseName.Parse(database).Value}' AND pid <> pg_backend_pid()";

    public static string Rename(string from, string to) => $"ALTER DATABASE {SqlIdentifier.Quoted(from)} RENAME TO {SqlIdentifier.Quoted(to)}";

    public static string CreateDatabase(string database, string role) => AppSqlBuilder.CreateDatabase(database, role);

    public static IReadOnlyList<string> Privileges(string database, string role) => AppSqlBuilder.Privileges(database, role, grantBackupRole: true);
}

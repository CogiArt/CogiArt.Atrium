// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Text.RegularExpressions;
using Atrium.Tool.Constants;
using Atrium.Tool.Postgres;

namespace Atrium.Tool.Apps;

/// <summary>
/// SQL for one app's role and database: a login role without superuser, database creation, role creation, replication or RLS bypass;
/// the database owned by that role and copied from template0 (nothing ever added to template1 reaches an app); every database
/// privilege revoked from PUBLIC; CONNECT for the app and the backup role. Names are
/// quoted identifiers that already passed the identifier rule; a password appears only as a SCRAM verifier, checked here.
/// </summary>
public static partial class AppSqlBuilder
{
    private const string PreRestoreInfix = "_prerestore_";
    private const string RetainedInfix = "_retained_";
    private const string RoleFlags = "LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION NOBYPASSRLS";

    public static string PreRestoreDatabases(string database, string role) => OwnedWithPrefix(database + PreRestoreInfix, role);

    public static string RetainedDatabases(string database, string role) => OwnedWithPrefix(database + RetainedInfix, role);

    public static string RoleExists(string role) =>
        $"SELECT count(*) FROM pg_catalog.pg_roles WHERE rolname = {Literal(role)}";

    public static string RoleMemberships(string role) =>
        "SELECT count(*) FROM pg_catalog.pg_auth_members m JOIN pg_catalog.pg_roles r ON r.oid = m.member "
        + $"WHERE r.rolname = {Literal(role)}";

    public static string RoleComment(string role) =>
        $"SELECT pg_catalog.shobj_description(oid, 'pg_authid') FROM pg_catalog.pg_roles WHERE rolname = {Literal(role)}";

    public static string DatabaseComment(string database) =>
        $"SELECT pg_catalog.shobj_description(oid, 'pg_database') FROM pg_catalog.pg_database WHERE datname = {Literal(database)}";

    public static string CommentOnRole(string role, string marker) =>
        $"COMMENT ON ROLE {SqlIdentifier.Quoted(role)} IS {Literal(marker)}";

    public static string CommentOnDatabase(string database, string marker) =>
        $"COMMENT ON DATABASE {SqlIdentifier.Quoted(database)} IS {Literal(marker)}";

    public static string DatabaseOwner(string database) =>
        $"SELECT pg_catalog.pg_get_userbyid(datdba) FROM pg_catalog.pg_database WHERE datname = {Literal(database)}";

    public static string CreateRole(string role, string verifier) =>
        $"CREATE ROLE {SqlIdentifier.Quoted(role)} {RoleFlags} PASSWORD {VerifierLiteral(verifier)}";

    public static string CreateRoleWithoutPassword(string role) =>
        $"CREATE ROLE {SqlIdentifier.Quoted(role)} {RoleFlags}";

    public static string RestrictRole(string role) => $"ALTER ROLE {SqlIdentifier.Quoted(role)} {RoleFlags}";

    public static string ResetRoleSettings(string role) => $"ALTER ROLE {SqlIdentifier.Quoted(role)} RESET ALL";

    public static string SetPassword(string role, string verifier) =>
        $"ALTER ROLE {SqlIdentifier.Quoted(role)} PASSWORD {VerifierLiteral(verifier)}";

    public static string SetLoginPassword(string role, string verifier) =>
        $"ALTER ROLE {SqlIdentifier.Quoted(role)} LOGIN PASSWORD {VerifierLiteral(verifier)}";

    public static string CreateDatabase(string database, string role) =>
        $"CREATE DATABASE {SqlIdentifier.Quoted(database)} OWNER {SqlIdentifier.Quoted(role)} TEMPLATE template0";

    public static string NoLogin(string role) => $"ALTER ROLE {SqlIdentifier.Quoted(role)} NOLOGIN";

    public static string TerminateSessions(string database) =>
        $"SELECT count(pg_catalog.pg_terminate_backend(pid)) FROM pg_catalog.pg_stat_activity WHERE datname = {Literal(database)} AND pid <> pg_catalog.pg_backend_pid()";

    public static string TerminateSessionsOfRole(string role) =>
        $"SELECT count(pg_catalog.pg_terminate_backend(pid)) FROM pg_catalog.pg_stat_activity WHERE usename = {Literal(role)} AND pid <> pg_catalog.pg_backend_pid()";

    public static string DropDatabase(string database) => $"DROP DATABASE IF EXISTS {SqlIdentifier.Quoted(database)} WITH (FORCE)";

    public static string DropRole(string role) => $"DROP ROLE IF EXISTS {SqlIdentifier.Quoted(role)}";

    public static string RenameDatabase(string from, string to) =>
        $"ALTER DATABASE {SqlIdentifier.Quoted(from)} RENAME TO {SqlIdentifier.Quoted(to)}";

    public static IReadOnlyList<string> Privileges(string database, string role, bool grantBackupRole)
    {
        var statements = new List<string>
        {
            $"REVOKE ALL ON DATABASE {SqlIdentifier.Quoted(database)} FROM PUBLIC",
            $"GRANT CONNECT, TEMPORARY ON DATABASE {SqlIdentifier.Quoted(database)} TO {SqlIdentifier.Quoted(role)}",
        };
        if (grantBackupRole)
        {
            statements.Add($"GRANT CONNECT ON DATABASE {SqlIdentifier.Quoted(database)} TO {SqlIdentifier.Quoted(AtriumNames.BackupRole)}");
        }

        return statements;
    }

    private static string OwnedWithPrefix(string prefix, string role) =>
        "SELECT datname FROM pg_catalog.pg_database WHERE pg_catalog.pg_get_userbyid(datdba) = " + Literal(role)
        + $" AND left(datname, {prefix.Length}) = {Literal(prefix)}";

    private static string Literal(string name) =>
        PlainName().IsMatch(name) ? $"'{name}'" : throw new ArgumentException($"'{name}' is not a plain lower case name.", nameof(name));

    private static string VerifierLiteral(string verifier) =>
        Verifier().IsMatch(verifier) ? $"'{verifier}'" : throw new ArgumentException("A role password must be a SCRAM-SHA-256 verifier.", nameof(verifier));

    [GeneratedRegex(@"^[a-z][a-z0-9_]{0,62}\z", RegexOptions.CultureInvariant)]
    private static partial Regex PlainName();

    [GeneratedRegex(@"^SCRAM-SHA-256\$[0-9]+:[A-Za-z0-9+/=]+\$[A-Za-z0-9+/=]+:[A-Za-z0-9+/=]+\z", RegexOptions.CultureInvariant)]
    private static partial Regex Verifier();
}

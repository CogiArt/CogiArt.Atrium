// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Apps;
using Atrium.Tool.Postgres;
using Shouldly;

namespace Atrium.Tool.Tests.Apps;

[TestFixture]
public class AppSqlBuilderTests
{
    private static readonly string Verifier = ScramVerifier.Create("not-a-real-password-but-long-enough");

    [Test]
    public void Sql_quotes_identifiers()
    {
        AppSqlBuilder.CreateRole("pennino", Verifier).ShouldStartWith("CREATE ROLE \"pennino\" ");
        AppSqlBuilder.CreateDatabase("pennino", "pennino").ShouldBe("CREATE DATABASE \"pennino\" OWNER \"pennino\" TEMPLATE template0");
        AppSqlBuilder.Privileges("pennino", "pennino", grantBackupRole: true).ShouldAllBe(sql => sql.Contains("\"pennino\""));
    }

    [Test]
    public void Sql_leaves_out_the_backup_role_grant_on_request()
    {
        AppSqlBuilder.Privileges("pennino", "pennino", grantBackupRole: false).ShouldNotContain(sql => sql.Contains("atrium_backup", StringComparison.Ordinal));
    }

    [Test]
    public void Sql_revokes_all_database_privileges_from_public()
    {
        AppSqlBuilder.Privileges("pennino", "pennino", grantBackupRole: true).ShouldContain("REVOKE ALL ON DATABASE \"pennino\" FROM PUBLIC");
    }

    [Test]
    public void Sql_grants_connect_to_the_app_and_the_backup_role_only()
    {
        var grants = AppSqlBuilder.Privileges("pennino", "pennino", grantBackupRole: true).Where(sql => sql.StartsWith("GRANT", StringComparison.Ordinal)).ToList();

        grants.ShouldBe(
        [
            "GRANT CONNECT, TEMPORARY ON DATABASE \"pennino\" TO \"pennino\"",
            "GRANT CONNECT ON DATABASE \"pennino\" TO \"atrium_backup\"",
        ]);
    }

    [Test]
    public void Sql_never_grants_superuser_or_createdb()
    {
        foreach (var sql in new[] { AppSqlBuilder.CreateRole("pennino", Verifier), AppSqlBuilder.RestrictRole("pennino") })
        {
            sql.ShouldContain("LOGIN NOSUPERUSER NOCREATEDB NOCREATEROLE NOREPLICATION NOBYPASSRLS");
            sql.Replace("NOSUPERUSER", string.Empty, StringComparison.Ordinal).ShouldNotContain("SUPERUSER");
            sql.Replace("NOCREATEDB", string.Empty, StringComparison.Ordinal).ShouldNotContain("CREATEDB");
        }
    }

    [Test]
    public void Password_reaches_sql_only_as_a_scram_verifier()
    {
        AppSqlBuilder.CreateRole("pennino", Verifier).ShouldEndWith($"PASSWORD '{Verifier}'");
        AppSqlBuilder.SetPassword("pennino", Verifier).ShouldBe($"ALTER ROLE \"pennino\" PASSWORD '{Verifier}'");
        Should.Throw<ArgumentException>(() => AppSqlBuilder.SetPassword("pennino", "plain-text-password"));
        Should.Throw<ArgumentException>(() => AppSqlBuilder.SetPassword("pennino", Verifier + "' SUPERUSER --"));
    }

    [Test]
    public void Lookups_accept_only_plain_identifiers()
    {
        AppSqlBuilder.RoleExists("pennino").ShouldBe("SELECT count(*) FROM pg_catalog.pg_roles WHERE rolname = 'pennino'");
        Should.Throw<ArgumentException>(() => AppSqlBuilder.RoleExists("a'b"));
        Should.Throw<ArgumentException>(() => AppSqlBuilder.DatabaseOwner("A"));
    }
}

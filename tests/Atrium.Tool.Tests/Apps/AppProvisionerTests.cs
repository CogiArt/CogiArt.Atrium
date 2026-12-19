// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Apps;
using Atrium.Tool.Cli;
using Atrium.Tool.Postgres;
using Atrium.Tool.Logging;
using Atrium.Tool.Tests.Ensure;
using Shouldly;

namespace Atrium.Tool.Tests.Apps;

[TestFixture]
public class AppProvisionerTests
{
    private FakePostgresAdmin _admin = null!;
    private SecretRedactor _redactor = null!;
    private string _dataDir = null!;
    private long _roles;
    private string? _owner;
    private long _hbaErrors;
    private long _memberships;
    private object? _reloaded;
    private bool _checkFails;

    [SetUp]
    public void SetUp()
    {
        _admin = new FakePostgresAdmin { Answer = Answer };
        _redactor = new SecretRedactor();
        _dataDir = Directory.CreateTempSubdirectory().FullName;
        File.WriteAllText(Path.Combine(_dataDir, "pg_hba.conf"), "previous\n");
        _roles = 0;
        _owner = null;
        _hbaErrors = 0;
        _memberships = 0;
        _reloaded = true;
        _checkFails = false;
    }

    [TearDown]
    public void TearDown() => Directory.Delete(_dataDir, true);

    [Test]
    public async Task New_app_gets_a_restricted_role_its_database_and_privileges()
    {
        var credentials = await Provisioner().EnsureAsync(AppId.Parse("pennino"), DatabaseName.Parse("pennino"), newPassword: false, CancellationToken.None);

        credentials.Role.ShouldBe("pennino");
        credentials.Database.Value.ShouldBe("pennino");
        credentials.NewPassword.ShouldNotBeNull();
        var changes = Changes();
        changes[0].ShouldStartWith("CREATE ROLE \"pennino\" LOGIN NOSUPERUSER");
        changes[0].ShouldContain("PASSWORD 'SCRAM-SHA-256$4096:");
        changes[1].ShouldBe("CREATE DATABASE \"pennino\" OWNER \"pennino\" TEMPLATE template0");
        changes.ShouldContain("REVOKE ALL ON DATABASE \"pennino\" FROM PUBLIC");
        _admin.Statements.ShouldAllBe(sql => !sql.Contains(credentials.NewPassword!));
        _redactor.Redact(credentials.NewPassword!).ShouldBe(SecretRedactor.Mask);
    }

    [Test]
    public async Task Existing_app_keeps_its_password_unless_a_new_one_is_asked_for()
    {
        _roles = 1;
        _owner = "pennino";

        var credentials = await Provisioner().EnsureAsync(AppId.Parse("pennino"), DatabaseName.Parse("pennino"), newPassword: false, CancellationToken.None);

        credentials.NewPassword.ShouldBeNull();
        var changes = Changes();
        changes[0].ShouldBe(AppSqlBuilder.RestrictRole("pennino"));
        changes.ShouldAllBe(sql => !sql.Contains("PASSWORD") && !sql.StartsWith("CREATE", StringComparison.Ordinal));
    }

    [Test]
    public async Task Existing_app_gets_a_new_password_when_asked()
    {
        _roles = 1;
        _owner = "pennino";

        var credentials = await Provisioner().EnsureAsync(AppId.Parse("pennino"), DatabaseName.Parse("pennino"), newPassword: true, CancellationToken.None);

        credentials.NewPassword.ShouldNotBeNull();
        Changes().ShouldContain(sql => sql.StartsWith("ALTER ROLE \"pennino\" PASSWORD 'SCRAM-SHA-256$", StringComparison.Ordinal));
    }

    [Test]
    public async Task Database_of_another_owner_is_refused_before_anything_changes()
    {
        _owner = "postgres";

        var failure = await Should.ThrowAsync<AtriumToolException>(
            () => Provisioner().EnsureAsync(AppId.Parse("pennino"), DatabaseName.Parse("pennino"), newPassword: false, CancellationToken.None));

        failure.Message.ShouldContain("postgres");
        Changes().ShouldBeEmpty();
    }

    [Test]
    public async Task Hba_lists_the_admin_and_per_app_app_and_backup_lines_then_reloads()
    {
        await Provisioner().ApplyAccessAsync(_dataDir, [new AppDatabase(DatabaseName.Parse("pennino"), "pennino"), new AppDatabase(DatabaseName.Parse("regista"), "regista")], CancellationToken.None);

        var lines = File.ReadAllLines(Path.Combine(_dataDir, "pg_hba.conf")).Where(line => !line.StartsWith('#')).ToList();
        lines.ShouldBe(
        [
            "host postgres atrium_admin 127.0.0.1/32 scram-sha-256",
            "host pennino pennino 127.0.0.1/32 scram-sha-256",
            "host pennino atrium_backup 127.0.0.1/32 scram-sha-256",
            "host regista regista 127.0.0.1/32 scram-sha-256",
            "host regista atrium_backup 127.0.0.1/32 scram-sha-256",
        ]);
        _admin.Statements[^1].ShouldBe("SELECT pg_catalog.pg_reload_conf()");
        Directory.GetFiles(_dataDir).Select(Path.GetFileName).ShouldBe(["pg_hba.conf"]);
    }

    [Test]
    public async Task Hba_that_postgres_rejects_is_rolled_back_and_never_reloaded()
    {
        _hbaErrors = 1;

        await Should.ThrowAsync<AtriumToolException>(
            () => Provisioner().ApplyAccessAsync(_dataDir, [new AppDatabase(DatabaseName.Parse("pennino"), "pennino")], CancellationToken.None));

        File.ReadAllText(Path.Combine(_dataDir, "pg_hba.conf")).ShouldBe("previous\n");
        _admin.Statements.ShouldNotContain("SELECT pg_catalog.pg_reload_conf()");
    }

    [Test]
    public async Task Existing_role_with_memberships_is_refused_before_anything_changes()
    {
        _roles = 1;
        _memberships = 1;

        var failure = await Should.ThrowAsync<AtriumToolException>(
            () => Provisioner().EnsureAsync(AppId.Parse("pennino"), DatabaseName.Parse("pennino"), newPassword: true, CancellationToken.None));

        failure.Message.ShouldContain("member");
        Changes().ShouldBeEmpty();
    }

    [Test]
    public async Task Existing_role_gets_its_settings_reset()
    {
        _roles = 1;
        _owner = "pennino";

        await Provisioner().EnsureAsync(AppId.Parse("pennino"), DatabaseName.Parse("pennino"), newPassword: false, CancellationToken.None);

        Changes().ShouldContain("ALTER ROLE \"pennino\" RESET ALL");
    }

    [Test]
    public async Task Hba_check_that_fails_restores_the_previous_file()
    {
        _checkFails = true;

        await Should.ThrowAsync<InvalidOperationException>(
            () => Provisioner().ApplyAccessAsync(_dataDir, [new AppDatabase(DatabaseName.Parse("pennino"), "pennino")], CancellationToken.None));

        File.ReadAllText(Path.Combine(_dataDir, "pg_hba.conf")).ShouldBe("previous\n");
    }

    [Test]
    public async Task Reload_that_postgres_refuses_restores_the_previous_file()
    {
        _reloaded = false;

        await Should.ThrowAsync<AtriumToolException>(
            () => Provisioner().ApplyAccessAsync(_dataDir, [new AppDatabase(DatabaseName.Parse("pennino"), "pennino")], CancellationToken.None));

        File.ReadAllText(Path.Combine(_dataDir, "pg_hba.conf")).ShouldBe("previous\n");
    }

    [Test]
    public void Credentials_never_print_the_password()
    {
        new AppCredentials("pennino", DatabaseName.Parse("pennino"), "s3cret-value").ToString().ShouldNotContain("s3cret-value");
    }

    private AppProvisioner Provisioner() => new(_admin, _redactor);

    private List<string> Changes() => _admin.Statements.Where(sql => !sql.StartsWith("SELECT", StringComparison.Ordinal)).ToList();

    private object? Answer(string sql) =>
        sql.Contains("pg_auth_members", StringComparison.Ordinal) ? _memberships
        : sql.Contains("pg_roles", StringComparison.Ordinal) ? _roles
        : sql.Contains("pg_database", StringComparison.Ordinal) ? _owner
        : sql.Contains("pg_hba_file_rules", StringComparison.Ordinal) ? (_checkFails ? throw new InvalidOperationException("connection lost") : _hbaErrors)
        : sql.Contains("pg_reload_conf", StringComparison.Ordinal) ? _reloaded
        : null;
}

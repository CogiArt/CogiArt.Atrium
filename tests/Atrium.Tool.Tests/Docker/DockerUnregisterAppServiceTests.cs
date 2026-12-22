// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Text.RegularExpressions;
using Atrium.Tool.Apps;
using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Platform.Docker;
using Atrium.Tool.Registry;
using Atrium.Tool.Tests.Logging;
using Atrium.Tool.Tests.Schema;
using Atrium.Tool.Tests.Support;
using Npgsql;
using Shouldly;

namespace Atrium.Tool.Tests.Docker;

[TestFixture]
public class DockerUnregisterAppServiceTests
{
    private const string Retained = "appa_retained_20261222";
    private static readonly DateTimeOffset Now = new(2026, 12, 22, 10, 0, 0, TimeSpan.Zero);

    private string _root = null!;
    private DockerAtriumLayout _layout = null!;
    private FakeUnixPermissions _permissions = null!;
    private FakeMountTable _mounts = null!;
    private FakeDockerDatabases _server = null!;
    private RegistryStore _store = null!;
    private TestLog _log = null!;
    private string _secrets = null!;

    [SetUp]
    public async Task SetUp()
    {
        _root = Directory.CreateTempSubdirectory().FullName;
        _layout = new DockerAtriumLayout(Folder("registry"), Folder("admin"), Folder("data"));
        _secrets = Folder("appa");
        _permissions = new FakeUnixPermissions();
        _mounts = new FakeMountTable();
        _server = new FakeDockerDatabases();
        _log = new TestLog();
        _store = new RegistryStore(_layout.Root, _log.For<RegistryStore>());
        _store.Write(RegistryJson.Parse(File.ReadAllText(SchemaFiles.SamplePath(SchemaFiles.RegistryEmpty))));
        await RegisterAsync("appa", "10001", _secrets);
        Forget();
    }

    [TearDown]
    public void TearDown()
    {
        _log.Dispose();
        Directory.Delete(_root, true);
    }

    [Test]
    public async Task Unregister_keeps_the_database_under_a_retained_name_and_closes_the_login()
    {
        await UnregisterAsync();

        var statements = _server.Admin.Statements.Where(sql => !sql.StartsWith("SELECT pg_catalog.pg_get_userbyid", StringComparison.Ordinal)).ToList();
        statements.ShouldContain("ALTER ROLE \"appa\" NOLOGIN");
        statements.ShouldContain($"ALTER DATABASE \"appa\" RENAME TO \"{Retained}\"");
        statements.ShouldNotContain(sql => sql.StartsWith("DROP", StringComparison.Ordinal));
        statements.FindIndex(sql => sql.Contains("pg_terminate_backend", StringComparison.Ordinal))
            .ShouldBeLessThan(statements.FindIndex(sql => sql.StartsWith("ALTER DATABASE", StringComparison.Ordinal)));
        _server.Databases.Keys.ShouldBe([Retained]);
        var registry = _store.Read()!;
        registry.Apps.ShouldBeEmpty();
        var entry = registry.Retained.ShouldHaveSingleItem();
        entry.App.ShouldBe("appa");
        entry.Database.ShouldBe(Retained);
        entry.Role.ShouldBe("appa");
        entry.Since.ShouldBe(Now);
    }

    [Test]
    public async Task Mounted_secrets_volume_loses_the_connection_string_and_gets_its_owner_and_mode_back()
    {
        var password = new NpgsqlConnectionStringBuilder(File.ReadAllText(ConnectionFile)).Password!;
        var original = new UnixOwnership(UnixAccount.Parse("10001"), UnixFileMode.UserRead | UnixFileMode.UserExecute);
        _permissions.State[_secrets] = original;

        await UnregisterAsync();

        File.Exists(ConnectionFile).ShouldBeFalse();
        File.Exists(Path.Combine(_secrets, SecretNames.RegistryPath)).ShouldBeTrue();
        _permissions.Calls[0].ShouldBe((_secrets, "owner 0:0"));
        _permissions.State[_secrets].ShouldBe(original);
        _log.Redactor.Redact("value " + password).ShouldNotContain(password);
        _log.Sink.AllText.ShouldContain("Connection string deleted");
    }

    [Test]
    public async Task Without_the_secrets_volume_it_succeeds_and_says_so()
    {
        _mounts.Mounted = _ => false;

        await UnregisterAsync();

        File.Exists(ConnectionFile).ShouldBeTrue();
        _permissions.Calls.ShouldBeEmpty();
        _store.Read()!.Apps.ShouldBeEmpty();
        _log.Sink.AllText.ShouldContain("not mounted");
    }

    [Test]
    public async Task Volume_holding_another_apps_secrets_is_refused_before_anything_changes()
    {
        File.WriteAllText(ConnectionFile, "Host=atrium-postgres;Username=appb;Password=abcdefghijklmnopqrstuvwxyzABCDEFGHIJ0123456");

        await RefusedUntouchedAsync("appa", AtriumExitCode.Error);

        File.Exists(ConnectionFile).ShouldBeTrue();
    }

    [Test]
    public async Task Database_of_another_owner_is_refused_before_anything_changes()
    {
        _server.Databases["appa"] = "appb";

        await RefusedUntouchedAsync("appa", AtriumExitCode.Error);

        File.Exists(ConnectionFile).ShouldBeTrue();
    }

    [Test]
    public async Task Existing_retained_name_is_refused_before_anything_changes()
    {
        _server.Databases[Retained] = "appa";

        await RefusedUntouchedAsync("appa", AtriumExitCode.Error);

        File.Exists(ConnectionFile).ShouldBeTrue();
    }

    [Test]
    public async Task Unknown_app_is_refused()
    {
        await RefusedUntouchedAsync("appz", AtriumExitCode.Error);
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task Without_an_installed_atrium_nothing_is_changed(bool removed)
    {
        if (removed)
        {
            var registry = _store.Read()!;
            _store.Write(registry with { Removed = true });
        }
        else
        {
            File.Delete(_layout.RegistryFile);
            File.Delete(_layout.RegistryFile + ".bak");
        }

        await RefusedUntouchedAsync("appa", AtriumExitCode.Error);
    }

    [Test]
    public async Task Registry_read_from_the_backup_is_refused()
    {
        var registry = _store.Read()!;
        _store.Write(registry);
        File.WriteAllText(_layout.RegistryFile, "{");

        await Should.ThrowAsync<AtriumToolException>(() => UnregisterAsync());

        _server.Admin.Statements.ShouldBeEmpty();
    }

    [Test]
    public async Task Second_run_succeeds_and_says_the_app_is_already_unregistered()
    {
        await UnregisterAsync();
        var registry = File.ReadAllText(_layout.RegistryFile);
        Forget();

        await UnregisterAsync();

        _server.Admin.Statements.ShouldNotContain(sql => Regex.IsMatch(sql, "^(CREATE|ALTER|GRANT|REVOKE|DROP)"));
        File.ReadAllText(_layout.RegistryFile).ShouldBe(registry);
        _permissions.Calls.ShouldBeEmpty();
        _log.Sink.AllText.ShouldContain("already unregistered");
    }

    [Test]
    public async Task Second_run_finishes_a_rename_that_a_crash_left_undone()
    {
        await UnregisterAsync();
        _server.Databases.Remove(Retained);
        _server.Databases["appa"] = "appa";
        Forget();

        await UnregisterAsync();

        _server.Admin.Statements.ShouldContain("ALTER ROLE \"appa\" NOLOGIN");
        _server.Databases.Keys.ShouldBe([Retained]);
    }

    [Test]
    public async Task Register_after_unregister_attaches_the_retained_database_with_a_new_password()
    {
        var first = new NpgsqlConnectionStringBuilder(File.ReadAllText(ConnectionFile)).Password;
        await UnregisterAsync();
        Forget();

        var credentials = await RegisterAsync("appa", "10001", _secrets);

        _server.Admin.Statements.ShouldContain($"ALTER DATABASE \"{Retained}\" RENAME TO \"appa\"");
        _server.Admin.Statements.ShouldNotContain(sql => sql.StartsWith("CREATE DATABASE", StringComparison.Ordinal));
        credentials.NewPassword.ShouldNotBeNull();
        credentials.NewPassword.ShouldNotBe(first);
        _server.Databases.Keys.ShouldBe(["appa"]);
        var registry = _store.Read()!;
        registry.Retained.ShouldBeEmpty();
        registry.Apps.ShouldHaveSingleItem().Id.ShouldBe("appa");
    }

    [Test]
    public async Task Register_refuses_to_attach_when_both_databases_exist()
    {
        await UnregisterAsync();
        _server.Databases["appa"] = "appa";
        Forget();

        var failure = await Should.ThrowAsync<AtriumToolException>(() => RegisterAsync("appa", "10001", _secrets));

        failure.Message.ShouldContain("Cannot re-attach");
        _server.Admin.Statements.ShouldNotContain(sql => Regex.IsMatch(sql, "^(CREATE|ALTER|GRANT|REVOKE|DROP)"));
        _store.Read()!.Retained.ShouldHaveSingleItem();
    }

    [Test]
    public async Task Sessions_of_the_role_end_in_every_database()
    {
        await UnregisterAsync();

        var statements = _server.Admin.Statements;
        var sessions = statements.FindIndex(sql => sql.Contains("pg_terminate_backend", StringComparison.Ordinal) && sql.Contains("usename = 'appa'", StringComparison.Ordinal));
        sessions.ShouldBeGreaterThan(statements.IndexOf("ALTER ROLE \"appa\" NOLOGIN"));
    }

    [Test]
    public async Task App_without_a_database_is_removed_without_a_retained_entry()
    {
        _server.Databases.Remove("appa");

        await UnregisterAsync();

        var registry = _store.Read()!;
        registry.Apps.ShouldBeEmpty();
        registry.Retained.ShouldBeEmpty();
        _server.Admin.Statements.ShouldContain("ALTER ROLE \"appa\" NOLOGIN");
        _server.Admin.Statements.ShouldNotContain(sql => sql.StartsWith("ALTER DATABASE", StringComparison.Ordinal));
        _log.Sink.AllText.ShouldContain("had no database");
    }

    [Test]
    public async Task Stale_registry_records_the_retained_database_so_register_attaches_it_again()
    {
        _server.Databases.Remove("appa");
        _server.Databases["appa_retained_20261101"] = "appa";
        _server.Databases["appa_retained_20261201"] = "appa";

        await UnregisterAsync();

        _store.Read()!.Retained.ShouldHaveSingleItem().Database.ShouldBe("appa_retained_20261201");
        _log.Sink.AllText.ShouldNotContain("no data is kept");
        await RegisterAsync("appa", "10001", _secrets);
        _server.Databases.Keys.ShouldContain("appa");
        _server.Admin.Statements.ShouldContain("ALTER DATABASE \"appa_retained_20261201\" RENAME TO \"appa\"");
        _server.Admin.Statements.ShouldNotContain(sql => sql.StartsWith("CREATE DATABASE", StringComparison.Ordinal));
    }

    [Test]
    public async Task Second_run_drops_a_retained_entry_whose_databases_are_gone()
    {
        await UnregisterAsync();
        _server.Databases.Clear();

        await UnregisterAsync();

        _store.Read()!.Retained.ShouldBeEmpty();
        var credentials = await RegisterAsync("appa", "10001", _secrets);
        credentials.NewPassword.ShouldNotBeNull();
        _server.Databases.Keys.ShouldBe(["appa"]);
    }

    [Test]
    public async Task Without_a_connection_file_it_does_not_claim_to_have_deleted_one()
    {
        File.Delete(ConnectionFile);

        await UnregisterAsync();

        _log.Sink.AllText.ShouldNotContain("Connection string deleted");
        _log.Sink.AllText.ShouldContain("holds no connection string");
    }

    [Test]
    public async Task Other_apps_stay_as_they_are()
    {
        var other = Folder("appb");
        await RegisterAsync("appb", "10002", other);
        var content = File.ReadAllText(Path.Combine(other, SecretNames.ConnectionString));
        Forget();

        await UnregisterAsync();

        File.ReadAllText(Path.Combine(other, SecretNames.ConnectionString)).ShouldBe(content);
        _server.Admin.Statements.ShouldNotContain(sql => sql.Contains("appb", StringComparison.Ordinal));
        _store.Read()!.Apps.ShouldHaveSingleItem().Id.ShouldBe("appb");
    }

    private string ConnectionFile => Path.Combine(_secrets, SecretNames.ConnectionString);

    private string Folder(string relative) => Directory.CreateDirectory(Path.Combine(_root, relative)).FullName;

    private void Forget()
    {
        _server.Admin.Statements.Clear();
        _permissions.Calls.Clear();
    }

    private async Task RefusedUntouchedAsync(string app, AtriumExitCode expected)
    {
        var registry = File.Exists(_layout.RegistryFile) ? File.ReadAllText(_layout.RegistryFile) : null;

        var failure = await Should.ThrowAsync<AtriumToolException>(() => UnregisterAsync(app));

        failure.Code.ShouldBe(expected);
        _server.Admin.Statements.ShouldNotContain(sql => Regex.IsMatch(sql, "^(CREATE|ALTER|GRANT|REVOKE|DROP)"));
        (File.Exists(_layout.RegistryFile) ? File.ReadAllText(_layout.RegistryFile) : null).ShouldBe(registry);
    }

    private DockerSecretsWriter Writer() => new(_layout, _permissions, _mounts, Path.Combine(_root, "run-secrets", "atrium-admin"));

    private Task<AppCredentials> RegisterAsync(string app, string account, string secrets) => new DockerRegisterAppService(
        _layout,
        new RecordingLock(_layout.LockFile),
        _store,
        _ => _server.Admin,
        Writer(),
        "atrium-postgres",
        _log.Redactor,
        TimeProvider.System,
        _log.For<DockerRegisterAppService>()).RunAsync(new RegisterAppOptions(AppId.Parse(app), account, app, secrets, null), CancellationToken.None);

    private Task UnregisterAsync(string app = "appa") => new DockerUnregisterAppService(
        new RecordingLock(_layout.LockFile),
        _store,
        _ => _server.Admin,
        Writer(),
        _log.Redactor,
        new FixedTimeProvider(Now, TimeZoneInfo.Utc),
        _log.For<DockerUnregisterAppService>()).RunAsync(AppId.Parse(app), CancellationToken.None);
}

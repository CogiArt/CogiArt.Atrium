// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Diagnostics;
using System.Text.RegularExpressions;
using Atrium.Tool.Apps;
using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Platform.Docker;
using Atrium.Tool.Registry;
using Atrium.Tool.Tests.Ensure;
using Atrium.Tool.Tests.Schema;
using Atrium.Tool.Tests.Support;
using Npgsql;
using Shouldly;

namespace Atrium.Tool.Tests.Docker;

[TestFixture]
public class DockerRegisterAppServiceTests
{
    private const string PostgresHost = "atrium-postgres";

    private string _root = null!;
    private DockerAtriumLayout _layout = null!;
    private FakeUnixPermissions _permissions = null!;
    private FakeMountTable _mounts = null!;
    private FakePostgresAdmin _admin = null!;
    private RegistryStore _store = null!;
    private TestLog _log = null!;
    private Dictionary<string, string> _databases = null!;
    private HashSet<string> _roles = null!;
    private int _memberships;
    private string _secrets = null!;
    private string _adminSecret = null!;

    [SetUp]
    public void SetUp()
    {
        _root = Directory.CreateTempSubdirectory().FullName;
        _layout = new DockerAtriumLayout(Folder("registry"), Folder("admin"), Folder("data"));
        _adminSecret = Path.Combine(Folder("run-secrets"), "atrium-admin");
        _secrets = Folder("appa");
        _permissions = new FakeUnixPermissions();
        _mounts = new FakeMountTable();
        _databases = [];
        _roles = [];
        _memberships = 0;
        _admin = new FakePostgresAdmin { Answer = Answer, OnExecute = Apply };
        _log = new TestLog();
        _store = new RegistryStore(_layout.Root, _log.For<RegistryStore>());
        _store.Write(RegistryJson.Parse(File.ReadAllText(SchemaFiles.SamplePath(SchemaFiles.RegistryEmpty))));
    }

    [TearDown]
    public void TearDown()
    {
        _log.Dispose();
        foreach (var link in new DirectoryInfo(_secrets).EnumerateFileSystemInfos().Where(entry => entry.LinkTarget is not null))
        {
            Directory.Delete(link.FullName);
        }

        Directory.Delete(_root, true);
    }

    [Test]
    public async Task First_register_creates_role_database_connection_file_and_registry_entry()
    {
        var credentials = await Service().RunAsync(Options(), CancellationToken.None);

        credentials.NewPassword.ShouldNotBeNull();
        var connection = Connection();
        connection.Host.ShouldBe(PostgresHost);
        connection.Port.ShouldBe(_store.Read()!.Postgres.Port);
        connection.Database.ShouldBe("appa");
        connection.Username.ShouldBe("appa");
        connection.Password.ShouldBe(credentials.NewPassword);
        File.ReadAllText(ConnectionFile).ShouldBe(
            $"Host={PostgresHost};Port={_store.Read()!.Postgres.Port};Database=appa;Username=appa;Password={credentials.NewPassword};Require Auth=ScramSHA256");
        var bytes = File.ReadAllBytes(ConnectionFile);
        bytes[0].ShouldBe((byte)'H');
        bytes[^1].ShouldNotBe((byte)'\n');
        File.ReadAllText(Path.Combine(_secrets, SecretNames.RegistryPath)).ShouldBe(_layout.RegistryFile);
        Directory.GetFiles(_secrets).Length.ShouldBe(2);
        var entry = _store.Read()!.Apps.ShouldHaveSingleItem();
        entry.Id.ShouldBe("appa");
        entry.ServiceAccount.ShouldBe("10001:10001");
        entry.CredentialsDir.ShouldBe(_secrets);
        _admin.Statements.ShouldContain("GRANT CONNECT ON DATABASE \"appa\" TO \"atrium_backup\"");
        _admin.Statements.ShouldContain("REVOKE ALL ON DATABASE \"appa\" FROM PUBLIC");
        _admin.Statements.ShouldNotContain(sql => sql.Contains("pg_hba", StringComparison.Ordinal) || sql.Contains("pg_reload_conf", StringComparison.Ordinal));
    }

    [Test]
    public async Task Password_reaches_neither_sql_registry_nor_log()
    {
        var password = (await Service().RunAsync(Options(), CancellationToken.None)).NewPassword!;

        _admin.Statements.ShouldNotContain(sql => sql.Contains(password, StringComparison.Ordinal));
        File.ReadAllText(_layout.RegistryFile).ShouldNotContain(password);
        _log.Redactor.Redact("value " + password).ShouldNotContain(password);
    }

    [Test]
    public async Task Folder_is_taken_from_the_app_first_and_handed_over_last()
    {
        await Service().RunAsync(Options(), CancellationToken.None);

        _permissions.Calls[0].ShouldBe((_secrets, "owner 0:0"));
        _permissions.Calls[1].ShouldBe((_secrets, "mode 700"));
        _permissions.Calls[^2].ShouldBe((_secrets, "mode 500"));
        _permissions.Calls[^1].ShouldBe((_secrets, "owner 10001:10001"));
        _permissions.Calls.ShouldContain((ConnectionFile, "mode 400"));
        _permissions.Calls.ShouldContain((ConnectionFile, "owner 10001:10001"));
    }

    [Test]
    public async Task Second_register_keeps_the_password_and_reasserts_it_on_the_role()
    {
        var first = await Service().RunAsync(Options(), CancellationToken.None);
        var content = File.ReadAllText(ConnectionFile);
        var entry = _store.Read()!.Apps.Single();
        _admin.Statements.Clear();
        _permissions.Calls.Clear();

        var second = await Service().RunAsync(Options() with { AppVersion = "1.1.0" }, CancellationToken.None);

        second.NewPassword.ShouldBeNull();
        first.NewPassword.ShouldNotBeNull();
        File.ReadAllText(ConnectionFile).ShouldBe(content);
        _admin.Statements.Count(sql => sql.StartsWith("ALTER ROLE \"appa\" PASSWORD 'SCRAM-SHA-256$", StringComparison.Ordinal)).ShouldBe(1);
        _permissions.Calls.ShouldContain((ConnectionFile, "mode 400"));
        _permissions.Calls.ShouldContain((ConnectionFile, "owner 10001:10001"));
        var repaired = _store.Read()!.Apps.ShouldHaveSingleItem();
        repaired.RegisteredAt.ShouldBe(entry.RegisteredAt);
        repaired.AppVersion.ShouldBe("1.1.0");
        _log.Redactor.Redact(content).ShouldNotContain(first.NewPassword!);
    }

    [Test]
    public async Task Rotation_sets_a_new_password()
    {
        var first = await Service().RunAsync(Options(), CancellationToken.None);

        var second = await Service().RunAsync(Options() with { RotatePassword = true }, CancellationToken.None);

        second.NewPassword.ShouldNotBeNull();
        second.NewPassword.ShouldNotBe(first.NewPassword);
        Connection().Password.ShouldBe(second.NewPassword);
    }

    [Test]
    public async Task Failed_rotation_leaves_no_stale_connection_file_and_restores_the_folder()
    {
        await Service().RunAsync(Options(), CancellationToken.None);
        var original = _permissions.State[_secrets];
        _admin.FailExecute = true;

        await Should.ThrowAsync<InvalidOperationException>(() => Service().RunAsync(Options() with { RotatePassword = true }, CancellationToken.None));

        File.Exists(ConnectionFile).ShouldBeFalse();
        _permissions.State[_secrets].ShouldBe(original);
    }

    [TestCase("")]
    [TestCase("not a connection string")]
    [TestCase("Host=atrium-postgres;Username=appa;Database=appa")]
    [TestCase("Host=atrium-postgres;Username=appa;Password=short")]
    public async Task Connection_file_without_a_usable_password_gets_a_new_one(string content)
    {
        await Service().RunAsync(Options(), CancellationToken.None);
        File.WriteAllText(ConnectionFile, content);

        var credentials = await Service().RunAsync(Options(), CancellationToken.None);

        credentials.NewPassword.ShouldNotBeNull();
        Connection().Password.ShouldBe(credentials.NewPassword);
    }

    [Test]
    public async Task Missing_connection_file_of_a_registered_app_gets_a_new_password()
    {
        await Service().RunAsync(Options(), CancellationToken.None);
        File.Delete(ConnectionFile);

        var credentials = await Service().RunAsync(Options(), CancellationToken.None);

        credentials.NewPassword.ShouldNotBeNull();
        Connection().Password.ShouldBe(credentials.NewPassword);
    }

    [Test]
    public async Task Role_lost_with_the_cluster_gets_a_new_password_that_reaches_the_file()
    {
        var first = await Service().RunAsync(Options(), CancellationToken.None);
        _roles.Clear();
        _databases.Clear();

        var second = await Service().RunAsync(Options(), CancellationToken.None);

        second.NewPassword.ShouldNotBeNull();
        second.NewPassword.ShouldNotBe(first.NewPassword);
        Connection().Password.ShouldBe(second.NewPassword);
    }

    [Test]
    public async Task Role_created_by_someone_else_gets_a_password_set_by_atrium()
    {
        _roles.Add("appa");
        File.WriteAllText(ConnectionFile, "Host=atrium-postgres;Username=appa;Password=abcdefghijklmnopqrstuvwxyzABCDEFGHIJ0123456");

        var credentials = await Service().RunAsync(Options(), CancellationToken.None);

        credentials.NewPassword.ShouldNotBeNull();
        _admin.Statements.ShouldContain(sql => sql.StartsWith("ALTER ROLE \"appa\" PASSWORD", StringComparison.Ordinal));
        Connection().Password.ShouldBe(credentials.NewPassword);
    }

    [Test]
    public async Task Crash_before_the_registry_entry_is_repaired_by_the_next_run()
    {
        await Service().RunAsync(Options(), CancellationToken.None);
        var registry = _store.Read()!;
        _store.Write(registry with { Apps = [] });

        var credentials = await Service().RunAsync(Options(), CancellationToken.None);

        credentials.NewPassword.ShouldNotBeNull();
        Connection().Password.ShouldBe(credentials.NewPassword);
        _store.Read()!.Apps.ShouldHaveSingleItem();
    }

    [TestCase("10002:10002", "500")]
    [TestCase("0:0", "755")]
    public async Task Another_apps_secrets_folder_is_checked_after_the_lockout_and_gets_its_owner_and_mode_back(string owner, string mode)
    {
        const string foreign = "Host=atrium-postgres;Username=appb;Password=abcdefghijklmnopqrstuvwxyzABCDEFGHIJ0123456";
        File.WriteAllText(ConnectionFile, foreign);
        var original = new UnixOwnership(owner == "0:0" ? UnixAccount.Root : UnixAccount.Parse(owner), (UnixFileMode)Convert.ToInt32(mode, 8));
        _permissions.State[_secrets] = original;

        var failure = await Should.ThrowAsync<AtriumToolException>(() => Service().RunAsync(Options(), CancellationToken.None));

        failure.Code.ShouldBe(AtriumExitCode.Error);
        File.ReadAllText(ConnectionFile).ShouldBe(foreign);
        _permissions.Calls[0].ShouldBe((_secrets, "owner 0:0"));
        _permissions.Calls.ShouldNotContain((_secrets, "owner 10001:10001"));
        _permissions.State[_secrets].ShouldBe(original);
        _admin.Statements.ShouldNotContain(sql => Regex.IsMatch(sql, "^(CREATE|ALTER|GRANT|REVOKE|DROP)"));
        _store.Read()!.Apps.ShouldBeEmpty();
    }

    [Test]
    public async Task Rotation_refused_for_role_memberships_keeps_the_connection_file()
    {
        await Service().RunAsync(Options(), CancellationToken.None);
        var content = File.ReadAllText(ConnectionFile);
        _memberships = 1;

        await RefusedUntouched(Options() with { RotatePassword = true }, AtriumExitCode.Error);

        File.ReadAllText(ConnectionFile).ShouldBe(content);
    }

    [Test]
    public async Task Secrets_folder_that_is_no_mount_point_is_a_usage_error()
    {
        _mounts.Mounted = path => path != _secrets;

        await RefusedUntouched(Options(), AtriumExitCode.Usage);
    }

    [TestCase("app")]
    [TestCase("0")]
    [TestCase("0:100")]
    public async Task Account_that_is_no_numeric_non_root_uid_is_a_usage_error(string account)
    {
        await RefusedUntouched(Options() with { ServiceAccount = account }, AtriumExitCode.Usage);
    }

    [Test]
    public async Task Options_the_docker_flavour_does_not_have_are_usage_errors()
    {
        RegisterAppOptions[] unsupported =
        [
            Options() with { Models = ["parakeet-tdt-0.6b-v3-int8"] },
            Options() with { Models = [] },
            Options() with { KeyringDir = Folder("keyring") },
            Options() with { KeyringCertFile = Path.Combine(_root, "cert", "a.pfx") },
            Options() with { KeyringCertPasswordFile = Path.Combine(_root, "cert", "password") },
        ];

        foreach (var options in unsupported)
        {
            await RefusedUntouched(options, AtriumExitCode.Usage);
        }
    }

    [Test]
    public async Task Bad_service_name_version_or_relative_target_is_a_usage_error()
    {
        await RefusedUntouched(Options() with { ServiceName = "a b" }, AtriumExitCode.Usage);
        await RefusedUntouched(Options() with { AppVersion = "1.0" }, AtriumExitCode.Usage);
        await RefusedUntouched(Options() with { SecretsOut = "secrets" }, AtriumExitCode.Usage);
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
        }

        await RefusedUntouched(Options(), AtriumExitCode.Error);
    }

    [Test]
    public async Task App_that_needs_a_newer_atrium_is_refused_with_13()
    {
        await RefusedUntouched(Options() with { AtriumMinVersion = "99.0.0" }, AtriumExitCode.AtriumTooOld);
    }

    [Test]
    public async Task Database_cannot_change()
    {
        await Service().RunAsync(Options(), CancellationToken.None);
        _admin.Statements.Clear();
        _permissions.Calls.Clear();

        await RefusedUntouched(Options() with { Database = DatabaseName.Parse("appa_two") }, AtriumExitCode.Error);
    }

    [Test]
    public async Task Database_owned_by_another_role_is_refused_before_anything_changes()
    {
        _databases["appa"] = "appb";

        await RefusedUntouched(Options(), AtriumExitCode.Error);
    }

    [Test]
    public async Task Role_that_is_a_member_of_other_roles_is_refused()
    {
        _roles.Add("appa");
        _memberships = 1;

        var failure = await Should.ThrowAsync<AtriumToolException>(() => Service().RunAsync(Options(), CancellationToken.None));

        failure.Code.ShouldBe(AtriumExitCode.Error);
        _store.Read()!.Apps.ShouldBeEmpty();
    }

    [TestCase("10001")]
    [TestCase("10001:555")]
    public async Task Uid_of_another_app_is_refused(string account)
    {
        await Service().RunAsync(Options(), CancellationToken.None);
        _admin.Statements.Clear();
        _permissions.Calls.Clear();

        await RefusedUntouched(Options("appb", Folder("appb")) with { ServiceAccount = account }, AtriumExitCode.Error);
    }

    [Test]
    public async Task Second_app_gets_its_own_database_and_folder()
    {
        await Service().RunAsync(Options(), CancellationToken.None);
        var other = Folder("appb");

        await Service().RunAsync(Options("appb", other) with { ServiceAccount = "10002" }, CancellationToken.None);

        _store.Read()!.Apps.Select(app => app.Id).ShouldBe(["appa", "appb"]);
        File.ReadAllText(Path.Combine(other, SecretNames.ConnectionString)).ShouldContain("Database=appb");
    }

    [TestCase("appa")]
    [TestCase("appa/inner")]
    [TestCase("registry")]
    [TestCase("registry/inner")]
    [TestCase("admin")]
    [TestCase("data")]
    [TestCase("data/backups")]
    [TestCase("run-secrets")]
    [TestCase("")]
    public async Task Secrets_folder_overlapping_another_apps_or_atriums_folders_is_refused(string relative)
    {
        await Service().RunAsync(Options(), CancellationToken.None);
        _admin.Statements.Clear();
        _permissions.Calls.Clear();
        var target = relative.Length == 0 ? _root : Folder(relative);

        await RefusedUntouched(Options("appb", target) with { ServiceAccount = "10002" }, AtriumExitCode.Error);
    }

    [Test]
    public async Task Secrets_folder_that_is_not_mounted_is_a_usage_error()
    {
        var missing = Path.Combine(_root, "not-mounted");

        await RefusedUntouched(Options("appa", missing), AtriumExitCode.Usage);

        Directory.Exists(missing).ShouldBeFalse();
    }

    [TestCase(SecretNames.ConnectionString)]
    [TestCase("unrelated")]
    public async Task Planted_link_in_the_secrets_folder_is_refused_and_not_followed(string name)
    {
        var victim = Folder("victim");
        Link(Path.Combine(_secrets, name), victim);

        var failure = await Should.ThrowAsync<AtriumToolException>(() => Service().RunAsync(Options(), CancellationToken.None));

        failure.Code.ShouldBe(AtriumExitCode.Error);
        Directory.GetFileSystemEntries(victim).ShouldBeEmpty();
        _admin.Statements.ShouldBeEmpty();
    }

    [Test]
    public async Task Link_planted_between_validation_and_lockout_is_refused_and_the_folder_is_restored()
    {
        var victim = Folder("victim");
        var original = _permissions.Read(_secrets);
        _permissions.OnSetOwner = _ =>
        {
            _permissions.OnSetOwner = null;
            Link(ConnectionFile, victim);
        };

        var failure = await Should.ThrowAsync<AtriumToolException>(() => Service().RunAsync(Options(), CancellationToken.None));

        failure.Code.ShouldBe(AtriumExitCode.Error);
        Directory.GetFileSystemEntries(victim).ShouldBeEmpty();
        _permissions.Calls.ShouldNotContain((_secrets, "owner 10001:10001"));
        _permissions.State[_secrets].ShouldBe(original);
    }

    [Test]
    public async Task Failed_registry_write_restores_the_folder_and_the_next_run_repairs()
    {
        var original = new UnixOwnership(UnixAccount.Parse("10002"), UnixFileMode.UserRead | UnixFileMode.UserExecute);
        _permissions.State[_secrets] = original;

        await Should.ThrowAsync<IOException>(() => Service(new FailingRegistryStore(_store)).RunAsync(Options(), CancellationToken.None));

        _permissions.State[_secrets].ShouldBe(original);
        File.Exists(ConnectionFile).ShouldBeTrue();
        _store.Read()!.Apps.ShouldBeEmpty();

        var credentials = await Service().RunAsync(Options(), CancellationToken.None);

        Connection().Password.ShouldBe(credentials.NewPassword);
        _store.Read()!.Apps.ShouldHaveSingleItem();
        _permissions.State[_secrets].Owner.ShouldBe(UnixAccount.Parse("10001"));
    }

    [Test]
    public async Task Lockout_that_fails_after_it_took_effect_is_restored()
    {
        var original = new UnixOwnership(UnixAccount.Parse("10001"), UnixFileMode.UserRead | UnixFileMode.UserExecute);
        _permissions.State[_secrets] = original;
        _permissions.OnSetOwner = _ =>
        {
            _permissions.OnSetOwner = null;
            throw new TimeoutException("chown");
        };

        await Should.ThrowAsync<TimeoutException>(() => Service().RunAsync(Options(), CancellationToken.None));

        _permissions.State[_secrets].ShouldBe(original);
    }

    [Test]
    public async Task Bad_service_account_of_another_registry_entry_is_reported_as_an_error()
    {
        await Service().RunAsync(Options(), CancellationToken.None);
        var registry = _store.Read()!;
        _store.Write(registry with { Apps = [registry.Apps.Single() with { ServiceAccount = "somebody" }] });
        _admin.Statements.Clear();
        _permissions.Calls.Clear();

        var failure = await RefusedUntouched(Options("appb", Folder("appb")) with { ServiceAccount = "10002" }, AtriumExitCode.Error);

        failure.Message.ShouldContain("appa");
        failure.Message.ShouldContain("somebody");
    }

    private string ConnectionFile => Path.Combine(_secrets, SecretNames.ConnectionString);

    private NpgsqlConnectionStringBuilder Connection() => new(File.ReadAllText(ConnectionFile));

    private string Folder(string relative) => Directory.CreateDirectory(Path.Combine(_root, relative.Replace('/', Path.DirectorySeparatorChar))).FullName;

    private static void Link(string link, string target)
    {
        if (!OperatingSystem.IsWindows())
        {
            Directory.CreateSymbolicLink(link, target);
            return;
        }

        using var junction = Process.Start(new ProcessStartInfo("cmd.exe", ["/c", "mklink", "/J", link, target]) { RedirectStandardOutput = true })!;
        junction.WaitForExit();
        junction.ExitCode.ShouldBe(0);
    }

    private async Task<AtriumToolException> RefusedUntouched(RegisterAppOptions options, AtriumExitCode expected)
    {
        var registry = File.Exists(_layout.RegistryFile) ? File.ReadAllText(_layout.RegistryFile) : null;
        _admin.Statements.Clear();
        _permissions.Calls.Clear();

        var failure = await Should.ThrowAsync<AtriumToolException>(() => Service().RunAsync(options, CancellationToken.None));

        failure.Code.ShouldBe(expected);
        _admin.Statements.ShouldNotContain(sql => Regex.IsMatch(sql, "^(CREATE|ALTER|GRANT|REVOKE|DROP)"));
        _permissions.Calls.ShouldBeEmpty();
        (File.Exists(_layout.RegistryFile) ? File.ReadAllText(_layout.RegistryFile) : null).ShouldBe(registry);
        return failure;
    }

    private RegisterAppOptions Options(string app = "appa", string? secrets = null) =>
        new(AppId.Parse(app), "10001", app, secrets ?? _secrets, null);

    private DockerRegisterAppService Service(IRegistryStore? store = null) => new(
        _layout,
        new RecordingLock(_layout.LockFile),
        store ?? _store,
        _ => _admin,
        new DockerSecretsWriter(_layout, _permissions, _mounts, _adminSecret),
        PostgresHost,
        _log.Redactor,
        TimeProvider.System,
        _log.For<DockerRegisterAppService>());

    private object? Answer(string sql)
    {
        var name = Regex.Match(sql, "'([a-z0-9_]+)'").Groups[1].Value;
        if (sql.Contains("pg_get_userbyid", StringComparison.Ordinal))
        {
            return _databases.GetValueOrDefault(name);
        }

        if (sql.Contains("pg_auth_members", StringComparison.Ordinal))
        {
            return (long)_memberships;
        }

        return sql.Contains("pg_roles", StringComparison.Ordinal) ? (_roles.Contains(name) ? 1L : 0L) : 1;
    }

    private void Apply(string sql)
    {
        var role = Regex.Match(sql, "^CREATE ROLE \"([a-z0-9_]+)\"");
        if (role.Success)
        {
            _roles.Add(role.Groups[1].Value);
        }

        var database = Regex.Match(sql, "^CREATE DATABASE \"([a-z0-9_]+)\" OWNER \"([a-z0-9_]+)\"");
        if (database.Success)
        {
            _databases[database.Groups[1].Value] = database.Groups[2].Value;
        }
    }
}

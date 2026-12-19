// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Apps;
using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Locking;
using Atrium.Tool.Logging;
using Atrium.Tool.Paths;
using Atrium.Tool.Registry;
using Atrium.Tool.Secrets;
using Atrium.Tool.Tests.Ensure;
using Atrium.Tool.Tests.Schema;
using Atrium.Tool.Tests.Support;
using Microsoft.Extensions.Logging.Abstractions;
using Atrium.Tool.Speech;
using Shouldly;

namespace Atrium.Tool.Tests.Apps;

[TestFixture]
[Platform("Win")]
public class RegisterAppServiceTests
{
    private const string ServiceSid = "S-1-5-80-1";

    private string _root = null!;
    private WindowsAtriumLayout _layout = null!;
    private FakeAclWriter _acl = null!;
    private FakePostgresAdmin _admin = null!;
    private RegistryStore _store = null!;
    private TestLog _log = null!;
    private Dictionary<string, string> _databases = null!;
    private int _roles;
    private string _secrets = null!;

    [SetUp]
    public void SetUp()
    {
        _root = Directory.CreateTempSubdirectory().FullName;
        _layout = new WindowsAtriumLayout(Path.Combine(_root, "data"), Path.Combine(_root, "program"));
        Directory.CreateDirectory(_layout.Admin);
        SecretFile.Write(Path.Combine(_layout.Admin, AtriumPaths.PgSuperuserFile), "superuser-password");
        var dataDir = Directory.CreateDirectory(Path.Combine(_layout.PgDataRoot, "19")).FullName;
        File.WriteAllText(Path.Combine(dataDir, "pg_hba.conf"), "previous\n");
        _acl = new FakeAclWriter();
        _databases = [];
        _roles = 0;
        _admin = new FakePostgresAdmin { Answer = Answer };
        _log = new TestLog();
        _store = new RegistryStore(_layout.Root, _log.For<RegistryStore>());
        var empty = RegistryJson.Parse(File.ReadAllText(SchemaFiles.SamplePath(SchemaFiles.RegistryEmpty)));
        _store.Write(empty with { Postgres = empty.Postgres with { DataDir = dataDir } });
        _secrets = Path.Combine(Directory.CreateDirectory(Path.Combine(_root, "pennino")).FullName, "secrets");
    }

    [TearDown]
    public void TearDown()
    {
        _log.Dispose();
        Directory.Delete(_root, true);
    }

    [Test]
    public async Task First_register_creates_role_database_secrets_and_registry_entry()
    {
        var credentials = await Service().RunAsync(Options(), CancellationToken.None);

        credentials.NewPassword.ShouldNotBeNull();
        var connection = File.ReadAllText(Path.Combine(_secrets, SecretNames.ConnectionString));
        connection.ShouldContain("Port=5580");
        File.ReadAllText(Path.Combine(_secrets, SecretNames.RegistryPath)).ShouldBe(_layout.RegistryFile);
        var entry = _store.Read()!.Apps.ShouldHaveSingleItem();
        entry.Id.ShouldBe("pennino");
        entry.CredentialsDir.ShouldBe(_secrets);
        entry.ServiceAccount.ShouldBe(@"NT SERVICE\KlacksPennino");
        File.ReadAllText(Path.Combine(_store.Read()!.Postgres.DataDir, "pg_hba.conf")).ShouldContain("pennino");
    }

    [Test]
    public async Task Second_register_is_repair_not_duplicate()
    {
        await Service().RunAsync(Options(), CancellationToken.None);
        var first = _store.Read()!.Apps.Single();
        var connection = File.ReadAllText(Path.Combine(_secrets, SecretNames.ConnectionString));
        _roles = 1;
        _databases["pennino"] = "pennino";
        _admin.Statements.Clear();

        var credentials = await Service().RunAsync(Options() with { AppVersion = "1.1.0" }, CancellationToken.None);

        credentials.NewPassword.ShouldBeNull();
        _admin.Statements.ShouldNotContain(sql => sql.Contains("PASSWORD", StringComparison.Ordinal));
        File.ReadAllText(Path.Combine(_secrets, SecretNames.ConnectionString)).ShouldBe(connection);
        var entry = _store.Read()!.Apps.ShouldHaveSingleItem();
        entry.RegisteredAt.ShouldBe(first.RegisteredAt);
        entry.AppVersion.ShouldBe("1.1.0");
    }

    [Test]
    public async Task Role_that_exists_before_the_first_register_gets_a_password_set_by_atrium()
    {
        _roles = 1;

        var credentials = await Service().RunAsync(Options(), CancellationToken.None);

        credentials.NewPassword.ShouldNotBeNull();
        _admin.Statements.ShouldContain(sql => sql.StartsWith("ALTER ROLE \"pennino\" PASSWORD", StringComparison.Ordinal));
    }

    [Test]
    public async Task Missing_connection_string_of_a_registered_app_rotates_the_password()
    {
        await Service().RunAsync(Options(), CancellationToken.None);
        File.Delete(Path.Combine(_secrets, SecretNames.ConnectionString));
        _roles = 1;
        _databases["pennino"] = "pennino";

        var credentials = await Service().RunAsync(Options(), CancellationToken.None);

        credentials.NewPassword.ShouldNotBeNull();
        File.Exists(Path.Combine(_secrets, SecretNames.ConnectionString)).ShouldBeTrue();
    }

    [Test]
    public async Task Failed_rotation_leaves_no_stale_connection_string()
    {
        await Service().RunAsync(Options(), CancellationToken.None);
        _roles = 1;
        _databases["pennino"] = "pennino";
        _admin.FailExecute = true;

        await Should.ThrowAsync<InvalidOperationException>(() => Service().RunAsync(Options() with { RotatePassword = true }, CancellationToken.None));

        File.Exists(Path.Combine(_secrets, SecretNames.ConnectionString)).ShouldBeFalse();
    }

    [Test]
    public async Task Reattach_restores_retained_db_and_same_app_key()
    {
        await Service().RunAsync(Options(), CancellationToken.None);
        var key = File.ReadAllText(Path.Combine(_secrets, SecretNames.BackupKey));
        var registry = _store.Read()!;
        _store.Write(registry with { Apps = [], Retained = [new RetainedEntry("pennino", "pennino_retained_20261201", "pennino", DateTimeOffset.UnixEpoch)] });
        Directory.Delete(_secrets, true);
        _roles = 1;
        _databases["pennino_retained_20261201"] = "pennino";

        await Service().RunAsync(Options(), CancellationToken.None);

        _admin.Statements.ShouldContain("ALTER DATABASE \"pennino_retained_20261201\" RENAME TO \"pennino\"");
        File.ReadAllText(Path.Combine(_secrets, SecretNames.BackupKey)).ShouldBe(key);
        _store.Read()!.Retained.ShouldBeEmpty();
        _store.Read()!.Apps.ShouldHaveSingleItem();
    }

    [Test]
    public async Task Retained_and_live_database_both_present_is_refused()
    {
        var registry = _store.Read()!;
        _store.Write(registry with { Retained = [new RetainedEntry("pennino", "pennino_retained_20261201", "pennino", DateTimeOffset.UnixEpoch)] });
        _databases["pennino_retained_20261201"] = "pennino";
        _databases["pennino"] = "pennino";

        var failure = await Should.ThrowAsync<AtriumToolException>(() => Service().RunAsync(Options(), CancellationToken.None));

        failure.Code.ShouldBe(AtriumExitCode.Error);
        _admin.Statements.ShouldNotContain(sql => sql.StartsWith("ALTER", StringComparison.Ordinal) || sql.StartsWith("CREATE", StringComparison.Ordinal));
    }

    [Test]
    public async Task Refused_secrets_target_changes_nothing()
    {
        var registry = _store.Read()!;
        var regista = new AppEntry("regista", null, "1.0.0", "regista", "regista", "KlacksRegista", ServiceSid, "regista", [], DateTimeOffset.UnixEpoch, "1.0.0", CredentialsDir: _secrets);
        _store.Write(registry with { Apps = [regista] });

        await Should.ThrowAsync<AtriumToolException>(() => Service().RunAsync(Options(), CancellationToken.None));

        _admin.Statements.ShouldBeEmpty();
        _store.Read()!.Apps.ShouldHaveSingleItem().Id.ShouldBe("regista");
    }

    [Test]
    public async Task Without_an_installed_atrium_nothing_is_changed()
    {
        File.Delete(_layout.RegistryFile);

        var failure = await Should.ThrowAsync<AtriumToolException>(() => Service().RunAsync(Options(), CancellationToken.None));

        failure.Code.ShouldBe(AtriumExitCode.Error);
        _admin.Statements.ShouldBeEmpty();
    }

    [TestCase("../evil")]
    [TestCase("Model")]
    public async Task Bad_model_name_is_a_usage_error(string model)
    {
        var failure = await Should.ThrowAsync<AtriumToolException>(() => Service().RunAsync(Options() with { Models = [model] }, CancellationToken.None));

        failure.Code.ShouldBe(AtriumExitCode.Usage);
    }

    [Test]
    public async Task Repair_without_models_keeps_the_registered_needs_and_a_new_app_has_none()
    {
        await Service().RunAsync(Options(), CancellationToken.None);
        _roles = 1;
        _databases["pennino"] = "pennino";

        await Service().RunAsync(Options() with { Models = null }, CancellationToken.None);

        _store.Read()!.Apps.Single().Models.ShouldBe(["parakeet-tdt-0.6b-v3-int8"]);
    }

    [Test]
    public async Task New_app_without_models_has_no_needs()
    {
        await Service().RunAsync(Options() with { Models = null }, CancellationToken.None);

        _store.Read()!.Apps.Single().Models.ShouldBeEmpty();
    }

    [Test]
    public async Task Repair_with_another_database_is_refused()
    {
        await Service().RunAsync(Options(), CancellationToken.None);
        _admin.Statements.Clear();

        var failure = await Should.ThrowAsync<AtriumToolException>(() => Service().RunAsync(Options() with { Database = DatabaseName.Parse("pennino_two") }, CancellationToken.None));

        failure.Code.ShouldBe(AtriumExitCode.Error);
        _admin.Statements.ShouldBeEmpty();
    }

    [TestCase("other_role", "pennino")]
    [TestCase("pennino", "regista")]
    public async Task Retained_database_of_another_role_is_never_renamed(string retainedRole, string owner)
    {
        var registry = _store.Read()!;
        _store.Write(registry with { Retained = [new RetainedEntry("pennino", "pennino_retained_20261201", retainedRole, DateTimeOffset.UnixEpoch)] });
        _databases["pennino_retained_20261201"] = owner;

        await Should.ThrowAsync<AtriumToolException>(() => Service().RunAsync(Options(), CancellationToken.None));

        _admin.Statements.ShouldNotContain(sql => sql.StartsWith("ALTER", StringComparison.Ordinal) || sql.StartsWith("CREATE", StringComparison.Ordinal));
    }

    [Test]
    public async Task Retained_entry_whose_databases_are_both_gone_is_refused()
    {
        var registry = _store.Read()!;
        _store.Write(registry with { Retained = [new RetainedEntry("pennino", "pennino_retained_20261201", "pennino", DateTimeOffset.UnixEpoch)] });

        await Should.ThrowAsync<AtriumToolException>(() => Service().RunAsync(Options() with { Database = DatabaseName.Parse("pennino_two") }, CancellationToken.None));

        _admin.Statements.ShouldNotContain(sql => sql.StartsWith("CREATE", StringComparison.Ordinal));
    }

    [Test]
    public async Task Key_ring_folder_inside_the_secrets_folder_or_another_app_is_refused()
    {
        var regista = new AppEntry("regista", null, "1.0.0", "regista", "regista", "KlacksRegista", ServiceSid, "regista", [], DateTimeOffset.UnixEpoch, "1.0.0",
            CredentialsDir: Path.Combine(_root, "regista", "secrets"));
        var registry = _store.Read()!;
        _store.Write(registry with { Apps = [regista] });

        await Should.ThrowAsync<AtriumToolException>(() => Service().RunAsync(Options() with { KeyringDir = Path.Combine(_secrets, "keyring") }, CancellationToken.None));
        await Should.ThrowAsync<AtriumToolException>(() => Service().RunAsync(Options() with { KeyringDir = Path.Combine(_root, "regista", "secrets") }, CancellationToken.None));

        _admin.Statements.ShouldBeEmpty();
    }

    [Test]
    public async Task Password_file_in_the_own_secrets_folder_is_accepted()
    {
        await Should.NotThrowAsync(() => Service().RunAsync(Options() with { KeyringCertPasswordFile = Path.Combine(_secrets, "keyring-password") }, CancellationToken.None));
    }

    [TestCase("S-1-1-0")]
    [TestCase("S-1-5-11")]
    [TestCase("S-1-5-20")]
    public async Task Service_account_standing_for_many_accounts_is_a_usage_error(string sid)
    {
        var failure = await Should.ThrowAsync<AtriumToolException>(() => Service(_ => sid).RunAsync(Options(), CancellationToken.None));

        failure.Code.ShouldBe(AtriumExitCode.Usage);
        _admin.Statements.ShouldBeEmpty();
    }

    [Test]
    public async Task Bad_version_or_service_name_is_a_usage_error()
    {
        (await Should.ThrowAsync<AtriumToolException>(() => Service().RunAsync(Options() with { AppVersion = "1.0" }, CancellationToken.None))).Code.ShouldBe(AtriumExitCode.Usage);
        (await Should.ThrowAsync<AtriumToolException>(() => Service().RunAsync(Options() with { ServiceName = "a b\nc" }, CancellationToken.None))).Code.ShouldBe(AtriumExitCode.Usage);
    }

    [Test]
    public void Virtual_service_sid_matches_the_one_windows_derives()
    {
        ServiceAccountSid.VirtualServiceSid("TrustedInstaller").ShouldBe(WellKnownSids.TrustedInstaller);
    }

    [Test]
    public async Task Register_with_speech_writes_key_and_url_and_only_the_hash_to_the_client_file()
    {
        InstallSpeech();

        await Service().RunAsync(Options(), CancellationToken.None);

        var key = File.ReadAllText(Path.Combine(_secrets, SecretNames.SpeechApiKey));
        key.Length.ShouldBeGreaterThan(30);
        File.ReadAllText(Path.Combine(_secrets, SecretNames.SpeechLocalSttUrl)).ShouldBe("http://127.0.0.1:5575/");
        var clients = File.ReadAllText(new SpeechClientFile(_layout, _acl).Path);
        clients.ShouldContain("pennino " + SpeechClientFile.Hash(key) + "\n");
        clients.ShouldNotContain(key);
    }

    [Test]
    public async Task Repair_keeps_the_speech_key()
    {
        InstallSpeech();
        await Service().RunAsync(Options(), CancellationToken.None);
        var key = File.ReadAllText(Path.Combine(_secrets, SecretNames.SpeechApiKey));
        _roles = 1;
        _databases["pennino"] = "pennino";

        await Service().RunAsync(Options(), CancellationToken.None);

        File.ReadAllText(Path.Combine(_secrets, SecretNames.SpeechApiKey)).ShouldBe(key);
    }

    [Test]
    public async Task Lost_speech_key_secret_gets_a_new_key_and_hash()
    {
        InstallSpeech();
        await Service().RunAsync(Options(), CancellationToken.None);
        var key = File.ReadAllText(Path.Combine(_secrets, SecretNames.SpeechApiKey));
        File.Delete(Path.Combine(_secrets, SecretNames.SpeechApiKey));
        _roles = 1;
        _databases["pennino"] = "pennino";

        await Service().RunAsync(Options(), CancellationToken.None);

        var fresh = File.ReadAllText(Path.Combine(_secrets, SecretNames.SpeechApiKey));
        fresh.ShouldNotBe(key);
        File.ReadAllText(new SpeechClientFile(_layout, _acl).Path).ShouldContain("pennino " + SpeechClientFile.Hash(fresh));
    }

    [Test]
    public async Task App_id_with_underscore_is_refused_for_speech()
    {
        InstallSpeech();

        var failure = await Should.ThrowAsync<AtriumToolException>(
            () => Service().RunAsync(Options() with { App = AppId.Parse("pennino_two") }, CancellationToken.None));

        failure.Code.ShouldBe(AtriumExitCode.Usage);
        _store.Read()!.Apps.ShouldBeEmpty();
        _admin.Statements.ShouldBeEmpty();
    }

    [Test]
    public async Task Without_speech_no_speech_values_are_written()
    {
        await Service().RunAsync(Options(), CancellationToken.None);

        File.Exists(Path.Combine(_secrets, SecretNames.SpeechApiKey)).ShouldBeFalse();
        File.Exists(Path.Combine(_secrets, SecretNames.SpeechLocalSttUrl)).ShouldBeFalse();
    }

    [Test]
    public async Task Speech_key_that_no_longer_matches_its_hash_is_replaced()
    {
        InstallSpeech();
        await Service().RunAsync(Options(), CancellationToken.None);
        File.WriteAllText(Path.Combine(_secrets, SecretNames.SpeechApiKey), "edited-by-hand");
        _roles = 1;
        _databases["pennino"] = "pennino";

        await Service().RunAsync(Options(), CancellationToken.None);

        var fresh = File.ReadAllText(Path.Combine(_secrets, SecretNames.SpeechApiKey));
        fresh.ShouldNotBe("edited-by-hand");
        new SpeechClientFile(_layout, _acl).Matches("pennino", fresh).ShouldBeTrue();
    }

    private void InstallSpeech()
    {
        Directory.CreateDirectory(_layout.Speech);
        _store.Write(_store.Read()! with { Stt = new SttSection("1.3.0", 5575, "http://127.0.0.1:5575/") });
    }

    private RegisterAppOptions Options() => new(AppId.Parse("pennino"), @"NT SERVICE\KlacksPennino", "KlacksPennino", _secrets, ["parakeet-tdt-0.6b-v3-int8"]);

    private RegisterAppService Service() => Service(_ => ServiceSid);

    private RegisterAppService Service(Func<string, string> resolveSid) => new(
        _layout,
        new LinuxProvisioningLock(Path.Combine(_root, "test.lock")),
        _store,
        (_, _) => _admin,
        new WindowsKeyPerFileSecretsWriter(_layout, _acl),
        new AppKeyStore(_layout, new XorProtector(), _acl),
        _acl,
        resolveSid,
        new SecretRedactor(),
        TimeProvider.System,
        NullLogger<RegisterAppService>.Instance);

    private object? Answer(string sql)
    {
        if (sql.Contains("pg_auth_members", StringComparison.Ordinal))
        {
            return 0;
        }

        if (sql.Contains("pg_roles", StringComparison.Ordinal))
        {
            return _roles;
        }

        if (sql.Contains("pg_database", StringComparison.Ordinal))
        {
            return _databases.FirstOrDefault(pair => sql.Contains("'" + pair.Key + "'", StringComparison.Ordinal)).Value;
        }

        return sql.Contains("pg_hba_file_rules", StringComparison.Ordinal) ? 0
            : sql.Contains("pg_reload_conf", StringComparison.Ordinal) ? true
            : null;
    }
}

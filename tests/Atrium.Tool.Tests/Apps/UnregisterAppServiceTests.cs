// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Apps;
using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Ensure;
using Atrium.Tool.Locking;
using Atrium.Tool.Logging;
using Atrium.Tool.Paths;
using Atrium.Tool.Platform.Windows;
using Atrium.Tool.Postgres;
using Atrium.Tool.Registry;
using Atrium.Tool.Secrets;
using Atrium.Tool.Tests.Ensure;
using Atrium.Tool.Tests.Logging;
using Atrium.Tool.Tests.Schema;
using Atrium.Tool.Tests.Support;
using Microsoft.Extensions.Logging.Abstractions;
using Atrium.Tool.Speech;
using Shouldly;

namespace Atrium.Tool.Tests.Apps;

[TestFixture]
[Platform("Win")]
public class UnregisterAppServiceTests
{
    private const string ServiceSid = "S-1-5-80-1";
    private static readonly DateTimeOffset Now = new(2026, 12, 19, 10, 0, 0, TimeSpan.Zero);

    private string _root = null!;
    private WindowsAtriumLayout _layout = null!;
    private FakeAclWriter _acl = null!;
    private FakeCluster _cluster = null!;
    private FakePostgresAdmin _admin = null!;
    private RegistryStore _store = null!;
    private TestLog _log = null!;
    private FakeServiceManager _services = null!;
    private FakeArpEntryWriter _arp = null!;
    private Ensure.FakeUrlSchemeWriter _urlScheme = null!;
    private RecordingProgramFilesRemover _programFiles = null!;
    private string _dataDir = null!;

    [SetUp]
    public void SetUp()
    {
        _preDelete.Clear();
        _preDeleteFailure = null;
        _root = Directory.CreateTempSubdirectory().FullName;
        _layout = new WindowsAtriumLayout(Path.Combine(_root, "data"), Path.Combine(_root, "program"));
        Directory.CreateDirectory(_layout.Admin);
        SecretFile.Write(Path.Combine(_layout.Admin, AtriumPaths.PgSuperuserFile), "superuser-password");
        _dataDir = Directory.CreateDirectory(Path.Combine(_layout.PgDataRoot, "19")).FullName;
        File.WriteAllText(Path.Combine(_dataDir, "pg_hba.conf"), "previous\n");
        _acl = new FakeAclWriter();
        _cluster = new FakeCluster();
        _admin = new FakePostgresAdmin { Answer = _cluster.Answer, OnExecute = _cluster.Execute };
        _log = new TestLog();
        _store = new RegistryStore(_layout.Root, _log.For<RegistryStore>());
        var empty = RegistryJson.Parse(File.ReadAllText(SchemaFiles.SamplePath(SchemaFiles.RegistryEmpty)));
        _store.Write(empty with { Postgres = empty.Postgres with { DataDir = _dataDir } });
        _services = new FakeServiceManager();
        _services.CreateOrUpdate(new ServiceSpec(AtriumNames.PostgresService, null, null, "pg_ctl", AtriumNames.NetworkServiceAccount));
        _arp = new FakeArpEntryWriter();
        _urlScheme = new Ensure.FakeUrlSchemeWriter();
        _arp.Write(new ArpEntry("1.0.0", "atrium remove", _layout.ProgramBase));
        _programFiles = new RecordingProgramFilesRemover();
    }

    [TearDown]
    public void TearDown()
    {
        _log.Dispose();
        Directory.Delete(_root, true);
    }

    private readonly List<string> _preDelete = [];
    private Exception? _preDeleteFailure;

    private Task PreDeleteBackup(AtriumRegistry registry, AppId app, CancellationToken cancellationToken)
    {
        _preDelete.Add(app.Value + ":" + _admin.Statements.Count);
        return _preDeleteFailure is null ? Task.CompletedTask : Task.FromException(_preDeleteFailure);
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Pre_delete_backup_runs_before_anything_changes(bool deleteData)
    {
        await RegisterAsync("pennino");
        var statementsBefore = _admin.Statements.Count;

        await Unregister().RunAsync(AppId.Parse("pennino"), deleteData, CancellationToken.None);

        _preDelete.ShouldBe([$"pennino:{statementsBefore}"]);
    }

    [Test]
    public async Task Failed_pre_delete_backup_stops_unregister_and_changes_nothing()
    {
        await RegisterAsync("pennino");
        var before = File.ReadAllText(_layout.RegistryFile);
        var statementsBefore = _admin.Statements.Count;
        _preDeleteFailure = new AtriumToolException(AtriumExitCode.Error, "Backup failed for: pennino.");

        var failure = await Should.ThrowAsync<AtriumToolException>(() => Unregister().RunAsync(AppId.Parse("pennino"), false, CancellationToken.None));

        failure.Message.ShouldContain("Backup failed");
        File.ReadAllText(_layout.RegistryFile).ShouldBe(before);
        _admin.Statements.Count.ShouldBe(statementsBefore);
    }

    [Test]
    public async Task Uninstall_A_keep_data_moves_to_retained_refcount_1()
    {
        await RegisterAsync("pennino");
        await RegisterAsync("regista");

        await Unregister().RunAsync(AppId.Parse("pennino"), deleteData: false, CancellationToken.None);

        var registry = _store.Read()!;
        registry.Apps.ShouldHaveSingleItem().Id.ShouldBe("regista");
        var retained = registry.Retained.ShouldHaveSingleItem();
        retained.Database.ShouldBe("pennino_retained_20261219");
        _cluster.Databases.ShouldContainKeyAndValue("pennino_retained_20261219", "pennino");
        _cluster.Databases.ShouldNotContainKey("pennino");
        _cluster.Roles["pennino"].ShouldBeFalse();
        File.ReadAllText(Path.Combine(_dataDir, "pg_hba.conf")).ShouldNotContain("pennino");
        File.Exists(Path.Combine(Secrets("pennino"), SecretNames.ConnectionString)).ShouldBeFalse();
        File.Exists(Path.Combine(_layout.Admin, AtriumPaths.AppKeysFolder, "pennino" + AtriumPaths.AppKeyExtension)).ShouldBeTrue();
        _arp.Deleted.ShouldBeFalse();
        _services.Exists(AtriumNames.PostgresService).ShouldBeTrue();
    }

    [Test]
    public async Task Retained_entries_do_not_count()
    {
        await RegisterAsync("pennino");
        await RegisterAsync("regista");
        await Unregister().RunAsync(AppId.Parse("pennino"), deleteData: false, CancellationToken.None);

        await Unregister().RunAsync(AppId.Parse("regista"), deleteData: false, CancellationToken.None);

        var registry = _store.Read()!;
        registry.Removed.ShouldBeTrue();
        registry.Apps.ShouldBeEmpty();
        registry.Retained.Count.ShouldBe(2);
        _arp.Deleted.ShouldBeTrue();
        _urlScheme.Removed.ShouldBe(1);
    }

    [Test]
    public async Task Uninstall_last_app_removes_services_and_arp_keeps_data()
    {
        await RegisterAsync("pennino");

        await Unregister().RunAsync(AppId.Parse("pennino"), deleteData: false, CancellationToken.None);

        _services.Exists(AtriumNames.PostgresService).ShouldBeFalse();
        _arp.Deleted.ShouldBeTrue();
        _programFiles.Removed.ShouldBe([_layout.ProgramBase]);
        Directory.Exists(_dataDir).ShouldBeTrue();
        Directory.Exists(_layout.Admin).ShouldBeTrue();
        _store.Read()!.Removed.ShouldBeTrue();
    }

    [Test]
    public async Task Remove_with_apps_exits_4_and_lists_them()
    {
        await RegisterAsync("pennino");
        await RegisterAsync("regista");

        var failure = Should.Throw<AtriumToolException>(() => Remove().Run(deleteData: false));

        failure.Code.ShouldBe(AtriumExitCode.AppsRegistered);
        failure.Message.ShouldContain("pennino, regista");
        _arp.Deleted.ShouldBeFalse();
        _services.Exists(AtriumNames.PostgresService).ShouldBeTrue();
    }

    [Test]
    public async Task Delete_data_drops_db_and_role()
    {
        await RegisterAsync("pennino");
        await RegisterAsync("regista");

        await Unregister().RunAsync(AppId.Parse("pennino"), deleteData: true, CancellationToken.None);

        _cluster.Databases.ShouldNotContainKey("pennino");
        _cluster.Roles.ShouldNotContainKey("pennino");
        var registry = _store.Read()!;
        registry.Apps.ShouldHaveSingleItem().Id.ShouldBe("regista");
        registry.Retained.ShouldBeEmpty();
        File.ReadAllText(Path.Combine(_dataDir, "pg_hba.conf")).ShouldNotContain("pennino");
    }

    [Test]
    public async Task Delete_data_on_retained_only_app_drops_them_and_clears_the_entries()
    {
        await RegisterAsync("pennino");
        await RegisterAsync("regista");
        await Unregister().RunAsync(AppId.Parse("pennino"), deleteData: false, CancellationToken.None);

        await Unregister().RunAsync(AppId.Parse("pennino"), deleteData: true, CancellationToken.None);

        _cluster.Databases.Keys.ShouldNotContain(name => name.StartsWith("pennino", StringComparison.Ordinal));
        _cluster.Roles.ShouldNotContainKey("pennino");
        _store.Read()!.Retained.ShouldBeEmpty();
    }

    [Test]
    public async Task Unregister_then_register_reattaches_the_same_database_and_key()
    {
        await RegisterAsync("pennino");
        await RegisterAsync("regista");
        var key = File.ReadAllText(Path.Combine(Secrets("pennino"), SecretNames.BackupKey));
        await Unregister().RunAsync(AppId.Parse("pennino"), deleteData: false, CancellationToken.None);

        await RegisterAsync("pennino");

        _cluster.Databases.ShouldContainKeyAndValue("pennino", "pennino");
        _cluster.Databases.ShouldNotContainKey("pennino_retained_20261219");
        _cluster.Roles["pennino"].ShouldBeTrue();
        File.ReadAllText(Path.Combine(Secrets("pennino"), SecretNames.BackupKey)).ShouldBe(key);
        File.Exists(Path.Combine(Secrets("pennino"), SecretNames.ConnectionString)).ShouldBeTrue();
        _store.Read()!.Retained.ShouldBeEmpty();
    }

    [Test]
    public async Task Crash_before_the_rename_still_reattaches()
    {
        await RegisterAsync("pennino");
        await RegisterAsync("regista");
        _cluster.Fail = sql => sql.Contains("RENAME TO", StringComparison.Ordinal);

        await Should.ThrowAsync<InvalidOperationException>(() => Unregister().RunAsync(AppId.Parse("pennino"), deleteData: false, CancellationToken.None));
        _store.Read()!.Retained.ShouldHaveSingleItem();
        _cluster.Fail = _ => false;

        await RegisterAsync("pennino");

        _cluster.Databases.ShouldContainKeyAndValue("pennino", "pennino");
        _cluster.Roles["pennino"].ShouldBeTrue();
        _store.Read()!.Retained.ShouldBeEmpty();
    }

    [Test]
    public async Task Existing_retained_name_of_today_is_refused_before_any_change()
    {
        await RegisterAsync("pennino");
        await RegisterAsync("regista");
        _cluster.Databases["pennino_retained_20261219"] = "pennino";
        _admin.Statements.Clear();

        await Should.ThrowAsync<AtriumToolException>(() => Unregister().RunAsync(AppId.Parse("pennino"), deleteData: false, CancellationToken.None));

        _admin.Statements.ShouldAllBe(sql => sql.StartsWith("SELECT", StringComparison.Ordinal));
        _store.Read()!.Apps.Count.ShouldBe(2);
    }

    [Test]
    public async Task Unknown_app_is_refused()
    {
        await RegisterAsync("regista");

        var failure = await Should.ThrowAsync<AtriumToolException>(() => Unregister().RunAsync(AppId.Parse("pennino"), deleteData: false, CancellationToken.None));

        failure.Code.ShouldBe(AtriumExitCode.Error);
    }

    [Test]
    public async Task Registry_read_from_backup_is_refused()
    {
        await RegisterAsync("pennino");
        await RegisterAsync("regista");
        File.WriteAllText(_layout.RegistryFile, "{ broken");

        await Should.ThrowAsync<AtriumToolException>(() => Unregister().RunAsync(AppId.Parse("pennino"), deleteData: false, CancellationToken.None));

        _arp.Deleted.ShouldBeFalse();
    }

    [Test]
    public async Task Remove_delete_data_is_refused_while_retained_databases_remain()
    {
        await RegisterAsync("pennino");
        await Unregister().RunAsync(AppId.Parse("pennino"), deleteData: false, CancellationToken.None);

        Should.Throw<AtriumToolException>(() => Remove().Run(deleteData: true));

        Directory.Exists(_dataDir).ShouldBeTrue();
    }

    [Test]
    public void Remove_delete_data_deletes_cluster_admin_and_registry_of_this_installation()
    {
        new ClusterMarker(_store.Read()!.InstallId, 19, Now).Write(_dataDir);

        Remove().Run(deleteData: true);

        Directory.Exists(_layout.PgDataRoot).ShouldBeFalse();
        Directory.Exists(_layout.Admin).ShouldBeFalse();
        File.Exists(_layout.RegistryFile).ShouldBeFalse();
        _arp.Deleted.ShouldBeTrue();
    }

    [Test]
    public void Remove_delete_data_refuses_a_cluster_of_another_installation()
    {
        new ClusterMarker(Guid.NewGuid(), 19, Now).Write(_dataDir);

        Should.Throw<AtriumToolException>(() => Remove().Run(deleteData: true));

        Directory.Exists(_dataDir).ShouldBeTrue();
        _arp.Deleted.ShouldBeFalse();
    }

    [Test]
    public async Task Keep_data_ends_the_sessions_of_the_app_database()
    {
        await RegisterAsync("pennino");
        await RegisterAsync("regista");

        await Unregister().RunAsync(AppId.Parse("pennino"), deleteData: false, CancellationToken.None);

        _admin.Statements.ShouldContain(sql => sql.Contains("pg_terminate_backend", StringComparison.Ordinal) && sql.Contains("'pennino'", StringComparison.Ordinal));
    }

    [Test]
    public async Task Delete_data_of_the_last_app_deletes_its_connection_string_and_removes_atrium_keeping_the_cluster()
    {
        await RegisterAsync("pennino");

        await Unregister().RunAsync(AppId.Parse("pennino"), deleteData: true, CancellationToken.None);

        File.Exists(Path.Combine(Secrets("pennino"), SecretNames.ConnectionString)).ShouldBeFalse();
        _cluster.Databases.ShouldNotContainKey("pennino");
        _arp.Deleted.ShouldBeTrue();
        Directory.Exists(_dataDir).ShouldBeTrue();
        _store.Read()!.Removed.ShouldBeTrue();
    }

    [Test]
    public async Task Unregister_after_removal_asks_for_ensure()
    {
        await RegisterAsync("pennino");
        await Unregister().RunAsync(AppId.Parse("pennino"), deleteData: false, CancellationToken.None);

        var failure = await Should.ThrowAsync<AtriumToolException>(() => Unregister().RunAsync(AppId.Parse("pennino"), deleteData: true, CancellationToken.None));

        failure.Message.ShouldContain("atrium ensure");
    }

    [Test]
    public async Task Bad_retained_name_is_refused_before_any_change()
    {
        await RegisterAsync("pennino");
        await RegisterAsync("regista");
        var registry = _store.Read()!;
        _store.Write(registry with { Retained = [new RetainedEntry("pennino", "regista", "pennino", Now)] });
        _admin.Statements.Clear();

        await Should.ThrowAsync<AtriumToolException>(() => Unregister().RunAsync(AppId.Parse("pennino"), deleteData: true, CancellationToken.None));

        _admin.Statements.ShouldBeEmpty();
        _cluster.Databases.ShouldContainKey("regista");
    }

    [TestCase("pennino_retained_20261219", true, "pennino")]
    [TestCase("pennino", false, null)]
    [TestCase("_retained_20261219", false, null)]
    [TestCase("pennino_retained_2026121x", false, null)]
    [TestCase("Bad-Name_retained_20261219", false, null)]
    public void Retained_name_gives_the_live_name(string retained, bool ok, string? live)
    {
        DatabaseName.TryLiveOf(retained, out var name).ShouldBe(ok);
        if (ok)
        {
            name.Value.ShouldBe(live);
        }
    }

    [Test]
    public async Task Delete_data_after_a_crash_before_the_rename_drops_the_live_named_database()
    {
        await RegisterAsync("pennino");
        await RegisterAsync("regista");
        _cluster.Fail = sql => sql.Contains("RENAME TO", StringComparison.Ordinal);
        await Should.ThrowAsync<InvalidOperationException>(() => Unregister().RunAsync(AppId.Parse("pennino"), deleteData: false, CancellationToken.None));
        _cluster.Fail = _ => false;

        await Unregister().RunAsync(AppId.Parse("pennino"), deleteData: true, CancellationToken.None);

        _cluster.Databases.ShouldNotContainKey("pennino");
        _cluster.Roles.ShouldNotContainKey("pennino");
        _store.Read()!.Retained.ShouldBeEmpty();
    }

    [Test]
    public async Task Retained_entry_naming_another_apps_role_is_refused()
    {
        await RegisterAsync("pennino");
        await RegisterAsync("regista");
        var registry = _store.Read()!;
        _store.Write(registry with { Retained = [new RetainedEntry("pennino", "pennino_retained_20261201", "regista", Now)] });
        _admin.Statements.Clear();

        await Should.ThrowAsync<AtriumToolException>(() => Unregister().RunAsync(AppId.Parse("pennino"), deleteData: true, CancellationToken.None));

        _admin.Statements.ShouldBeEmpty();
        _cluster.Roles["regista"].ShouldBeTrue();
    }

    [Test]
    public void Remove_delete_data_refuses_a_foreign_cluster_in_another_major_folder()
    {
        new ClusterMarker(_store.Read()!.InstallId, 19, Now).Write(_dataDir);
        var other = Directory.CreateDirectory(Path.Combine(_layout.PgDataRoot, "18")).FullName;
        File.WriteAllText(Path.Combine(other, "PG_VERSION"), "18");

        Should.Throw<AtriumToolException>(() => Remove().Run(deleteData: true));

        File.Exists(Path.Combine(other, "PG_VERSION")).ShouldBeTrue();
        _arp.Deleted.ShouldBeFalse();
    }

    [TestCase(false)]
    [TestCase(true)]
    public async Task Unregister_drops_client_line_in_both_modes(bool deleteData)
    {
        InstallSpeech();
        await RegisterAsync("pennino");
        await RegisterAsync("regista");

        await Unregister().RunAsync(AppId.Parse("pennino"), deleteData, CancellationToken.None);

        var clients = new SpeechClientFile(_layout, _acl);
        clients.Contains("pennino").ShouldBeFalse();
        clients.Contains("regista").ShouldBeTrue();
    }

    [Test]
    public async Task Reattach_issues_new_client_key()
    {
        InstallSpeech();
        await RegisterAsync("pennino");
        await RegisterAsync("regista");
        var before = File.ReadAllText(Path.Combine(Secrets("pennino"), SecretNames.SpeechApiKey));
        await Unregister().RunAsync(AppId.Parse("pennino"), deleteData: false, CancellationToken.None);

        await RegisterAsync("pennino");

        var after = File.ReadAllText(Path.Combine(Secrets("pennino"), SecretNames.SpeechApiKey));
        after.ShouldNotBe(before);
        File.ReadAllText(new SpeechClientFile(_layout, _acl).Path).ShouldContain("pennino " + SpeechClientFile.Hash(after));
    }

    private void InstallSpeech()
    {
        Directory.CreateDirectory(_layout.Speech);
        _store.Write(_store.Read()! with { Stt = new SttSection("1.3.0", 5575, "http://127.0.0.1:5575/") });
    }

    private string Secrets(string app) => Path.Combine(_root, app, "secrets");

    private Task RegisterAsync(string app) => new RegisterAppService(
        _layout,
        new LinuxProvisioningLock(Path.Combine(_root, "test.lock")),
        _store,
        (_, _) => _admin,
        new WindowsKeyPerFileSecretsWriter(_layout, _acl),
        new AppKeyStore(_layout, new XorProtector(), _acl),
        _acl,
        _ => ServiceSid,
        new SecretRedactor(),
        new FixedTimeProvider(Now, TimeZoneInfo.Utc),
        NullLogger<RegisterAppService>.Instance).RunAsync(
            new RegisterAppOptions(AppId.Parse(app), @"NT SERVICE\Klacks" + app, "Klacks" + app, Secrets(app), []),
            CancellationToken.None);

    private UnregisterAppService Unregister() => new(
        _layout,
        new LinuxProvisioningLock(Path.Combine(_root, "test.lock")),
        _store,
        (_, _) => _admin,
        new WindowsKeyPerFileSecretsWriter(_layout, _acl),
        _acl,
        Remove(),
        new SecretRedactor(),
        new FixedTimeProvider(Now, TimeZoneInfo.Utc),
        NullLogger<UnregisterAppService>.Instance,
        PreDeleteBackup);

    private RemoveService Remove() => new(
        _layout,
        new LinuxProvisioningLock(Path.Combine(_root, "test.lock")),
        _store,
        _services,
        _arp,
        new Ensure.FakeTaskScheduler(),
        _urlScheme,
        _programFiles,
        _acl,
        TextWriter.Null,
        NullLogger<RemoveService>.Instance);
}

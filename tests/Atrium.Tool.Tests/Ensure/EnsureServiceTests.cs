// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Text.Json.Nodes;
using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Ensure;
using Atrium.Tool.Localization;
using Atrium.Tool.Locking;
using Atrium.Tool.Paths;
using Atrium.Tool.Processes;
using Atrium.Tool.Registry;
using Atrium.Tool.Tests.Payload;
using Atrium.Tool.Tests.Ports;
using Atrium.Tool.Tests.Support;
using Shouldly;

namespace Atrium.Tool.Tests.Ensure;

[TestFixture]
public class EnsureServiceTests
{
    private const string Rid = "win-x64";

    private string _root = null!;
    private WindowsAtriumLayout _layout = null!;
    private FakeServiceManager _services = null!;
    private FakeArpEntryWriter _arp = null!;
    private readonly FakeTaskScheduler _tasks = new();
    private FakeUrlSchemeWriter _urlScheme = null!;
    private FakeEventLogSource _events = null!;
    private FakeAclWriter _acl = null!;
    private FakeProcessRunner _runner = null!;
    private FakePostgresAdmin _admin = null!;
    private FakePortProbe _probe = null!;
    private TestLog _log = null!;
    private StringWriter _output = null!;
    private string? _portOwner;
    private FakeLegacyDetector _legacy = null!;

    [SetUp]
    public void SetUp()
    {
        _root = Directory.CreateTempSubdirectory().FullName;
        _layout = new WindowsAtriumLayout(Path.Combine(_root, "data"), Path.Combine(_root, "program"));
        _services = new FakeServiceManager();
        _arp = new FakeArpEntryWriter();
        _urlScheme = new FakeUrlSchemeWriter();
        _events = new FakeEventLogSource();
        _acl = new FakeAclWriter();
        _runner = new FakeProcessRunner { Behaviour = FakeInitdb };
        _admin = new FakePostgresAdmin();
        _probe = new FakePortProbe();
        _log = new TestLog();
        _output = new StringWriter();
        _portOwner = null;
        _legacy = new FakeLegacyDetector(present: false);
    }

    [TearDown]
    public void TearDown()
    {
        _log.Dispose();
        _output.Dispose();
        Directory.Delete(_root, true);
    }

    [Test]
    public async Task Fresh_install_creates_program_files_cluster_service_arp_and_registry()
    {
        var outcome = await Run(Payload("1.0.0"));

        outcome.ShouldBe(EnsureOutcome.Installed);
        var registry = Store().Read()!;
        registry.AtriumVersion.ShouldBe("1.0.0");
        registry.Postgres.Port.ShouldBe(5580);
        registry.Postgres.Major.ShouldBe(19);
        registry.Postgres.DataDir.ShouldBe(_layout.PgData(19));
        registry.Postgres.BinDir.ShouldBe(Path.Combine(_layout.ProgramRoot("1.0.0"), "pgsql", "bin"));
        registry.Backup.RecoveryKey.State.ShouldBe(RecoveryKeyState.Missing);
        registry.Backup.RetentionDays.ShouldBe(14);
        File.Exists(Path.Combine(_layout.ProgramRoot("1.0.0"), "tool", "atrium.exe")).ShouldBeTrue();
        var service = _services.Services[AtriumNames.PostgresService];
        service.Account.ShouldBe("NT AUTHORITY\\NetworkService");
        service.BinaryPathWithArgs.ShouldContain("pg_ctl.exe\" runservice -N \"AtriumPostgres\" -D \"" + _layout.PgData(19) + "\"");
        _services.Running.ShouldContain(AtriumNames.PostgresService);
        _tasks.NightlyTool.ShouldBe(Path.Combine(_layout.ProgramRoot("1.0.0"), "tool", "atrium.exe"));
        _arp.Entry!.DisplayVersion.ShouldBe("1.0.0");
        _arp.Entry.UninstallString.ShouldBe("\"" + Path.Combine(_layout.ProgramRoot("1.0.0"), "tool", "atrium.exe") + "\" remove");
        _urlScheme.Registered.ShouldBe(Path.Combine(_layout.ProgramRoot("1.0.0"), "keyhelper", "atrium-keyhelper.exe"));
        _events.Registrations.ShouldBe(1);
        _admin.Statements.ShouldContain(sql => sql.Contains("BYPASSRLS") && sql.Contains("atrium_backup"));
        _admin.Statements.ShouldContain(sql => sql.Contains("pg_read_all_data"));
        _acl.Calls.ShouldContain(call => call.Path == _layout.RegistryFile && call.Spec == WindowsAtriumLayout.RegistryFileAcl);
        _output.ToString().ShouldContain("installed Atrium 1.0.0");
    }

    [Test]
    public async Task Written_registry_validates_against_the_schema()
    {
        await Run(Payload("1.0.0"));

        var result = Schema.SchemaFiles.Evaluate(Schema.SchemaFiles.Registry, JsonNode.Parse(File.ReadAllText(_layout.RegistryFile))!);

        result.IsValid.ShouldBeTrue();
    }

    [Test]
    public async Task Older_payload_changes_nothing_and_exits_0_with_note()
    {
        await Run(Payload("1.0.0"));
        var registryBefore = File.ReadAllText(_layout.RegistryFile);
        _services.Log.Clear();
        _runner.Calls.Clear();

        var outcome = await Run(Payload("0.9.0"));

        outcome.ShouldBe(EnsureOutcome.KeptNewer);
        _output.ToString().ShouldContain("kept newer Atrium 1.0.0");
        _services.Log.ShouldBeEmpty();
        File.ReadAllText(_layout.RegistryFile).ShouldBe(registryBefore);
        Directory.Exists(_layout.ProgramRoot("0.9.0")).ShouldBeFalse();
    }

    [Test]
    public async Task Equal_payload_repairs()
    {
        await Run(Payload("1.0.0"));
        var first = Store().Read()!;

        var outcome = await Run(Payload("1.0.0"));

        outcome.ShouldBe(EnsureOutcome.Repaired);
        var second = Store().Read()!;
        second.InstallId.ShouldBe(first.InstallId);
        second.Postgres.Port.ShouldBe(first.Postgres.Port);
        _runner.Calls.Count(call => call.FileName.EndsWith("initdb.exe", StringComparison.Ordinal)).ShouldBe(1);
    }

    [Test]
    public async Task Newer_payload_updates_and_keeps_port()
    {
        _probe = new FakePortProbe(5580);
        _portOwner = AtriumNames.PostgresService;
        await Run(Payload("1.0.0"), firstPortFree: 5581);
        var port = Store().Read()!.Postgres.Port;
        _services.Log.Clear();

        var outcome = await Run(Payload("1.0.1"));

        outcome.ShouldBe(EnsureOutcome.Updated);
        Store().Read()!.Postgres.Port.ShouldBe(port);
        Store().Read()!.AtriumVersion.ShouldBe("1.0.1");
        _services.Services[AtriumNames.PostgresService].BinaryPathWithArgs.ShouldContain(_layout.ProgramRoot("1.0.1"));
        _services.Log.ShouldBe(["stop AtriumPostgres", "config AtriumPostgres", "start AtriumPostgres"]);
        _arp.Entry!.DisplayVersion.ShouldBe("1.0.1");
    }

    [Test]
    public async Task Recorded_port_held_by_a_foreign_process_exits_7_and_changes_nothing()
    {
        await Run(Payload("1.0.0"));
        var registryBefore = File.ReadAllText(_layout.RegistryFile);
        _probe = new FakePortProbe(5580);
        _portOwner = "squatter";
        _services.Log.Clear();

        var failure = await Should.ThrowAsync<AtriumToolException>(() => Run(Payload("1.0.1")));

        failure.Code.ShouldBe(AtriumExitCode.PortProblem);
        failure.Message.ShouldContain("squatter");
        File.ReadAllText(_layout.RegistryFile).ShouldBe(registryBefore);
        _services.Log.ShouldBeEmpty();
    }

    [Test]
    public async Task Unknown_language_falls_back_to_en()
    {
        await Run(Payload("1.0.0"), language: "ja");

        _services.Services[AtriumNames.PostgresService].DisplayName.ShouldBe("Atrium Database");
    }

    [Test]
    public async Task First_install_sets_the_language_of_the_setup()
    {
        await Run(Payload("1.0.0"), language: "1031");

        _services.Services[AtriumNames.PostgresService].DisplayName.ShouldBe("Atrium Datenbank");
        _services.Services[AtriumNames.PostgresService].Description.ShouldNotBeNullOrWhiteSpace();
    }

    [Test]
    public async Task Second_app_language_does_not_rename_services()
    {
        await Run(Payload("1.0.0"), language: "de");

        await Run(Payload("1.0.0"), language: "fr");

        _services.Services[AtriumNames.PostgresService].DisplayName.ShouldBe("Atrium Datenbank");
    }

    [Test]
    public async Task Relabel_renames_on_repair()
    {
        await Run(Payload("1.0.0"), language: "de");

        await Run(Payload("1.0.0"), language: "it", relabel: true);

        _services.Services[AtriumNames.PostgresService].DisplayName.ShouldBe("Atrium Banca dati");
    }

    [Test]
    public async Task Distill_hint_with_legacy_present_exits_6()
    {
        _legacy = new FakeLegacyDetector(present: true);

        var failure = await Should.ThrowAsync<AtriumToolException>(() => Run(Payload("1.0.0"), appHint: "distill"));

        failure.Code.ShouldBe(AtriumExitCode.LegacyDistill);
        File.Exists(_layout.RegistryFile).ShouldBeFalse();
        _services.Services.ShouldBeEmpty();
        Directory.Exists(_layout.ProgramRoot("1.0.0")).ShouldBeFalse();
    }

    [Test]
    public async Task Allow_legacy_flag_suppresses_exit_6()
    {
        _legacy = new FakeLegacyDetector(present: true);

        (await Run(Payload("1.0.0"), appHint: "distill", allowLegacy: true)).ShouldBe(EnsureOutcome.Installed);
    }

    [Test]
    public async Task Pennino_without_hint_never_runs_detector()
    {
        _legacy = new FakeLegacyDetector(present: true);

        await Run(Payload("1.0.0"));
        await Run(Payload("1.0.0"), appHint: "pennino");

        _legacy.Calls.ShouldBe(0);
    }

    [Test]
    public async Task Removed_registry_with_marker_reuses_cluster()
    {
        await Run(Payload("1.0.0"));
        var before = Store().Read()!;
        Store().Write(before with { Removed = true });
        _services.Delete(AtriumNames.PostgresService);
        _runner.Calls.Clear();

        var outcome = await Run(Payload("1.0.0"));

        outcome.ShouldBe(EnsureOutcome.Installed);
        var after = Store().Read()!;
        after.Removed.ShouldBeFalse();
        after.InstallId.ShouldBe(before.InstallId);
        after.Postgres.Port.ShouldBe(before.Postgres.Port);
        _runner.Calls.ShouldBeEmpty();
        _services.Running.ShouldContain(AtriumNames.PostgresService);
    }

    [Test]
    public async Task Corrupt_payload_exits_1_before_anything_is_changed()
    {
        var payload = Payload("1.0.0");
        File.AppendAllText(Path.Combine(payload, "pgsql", "share", "postgres.bki"), "tampered");

        var failure = await Should.ThrowAsync<AtriumToolException>(() => Run(payload));

        failure.Code.ShouldBe(AtriumExitCode.Error);
        Directory.Exists(_layout.Root).ShouldBeFalse();
        _services.Log.ShouldBeEmpty();
        _arp.Entry.ShouldBeNull();
    }

    [Test]
    public async Task Payload_with_another_postgres_major_is_refused()
    {
        var payload = Payload("1.0.0");
        var manifest = JsonNode.Parse(File.ReadAllText(Path.Combine(payload, "payload.json")))!;
        manifest["postgres"]!["major"] = 20;
        File.WriteAllText(Path.Combine(payload, "payload.json"), manifest.ToJsonString());

        (await Should.ThrowAsync<AtriumToolException>(() => Run(payload))).Code.ShouldBe(AtriumExitCode.Error);
        _services.Log.ShouldBeEmpty();
    }

    [Test]
    public async Task Failure_after_the_service_started_is_repaired_with_the_same_id_and_port()
    {
        _admin.FailExecute = true;
        await Should.ThrowAsync<InvalidOperationException>(() => Run(Payload("1.0.0")));
        File.Exists(_layout.RegistryFile).ShouldBeFalse();
        var marker = Atrium.Tool.Postgres.ClusterMarker.CheckOwnership(_layout.PgData(19), MarkerId());
        _admin.FailExecute = false;
        _probe = new FakePortProbe(5580);
        _portOwner = AtriumNames.PostgresService;

        var outcome = await Run(Payload("1.0.0"));

        outcome.ShouldBe(EnsureOutcome.Installed);
        var registry = Store().Read()!;
        registry.InstallId.ShouldBe(marker!.InstallId);
        registry.Postgres.Port.ShouldBe(5580);
        _runner.Calls.Count(call => call.FileName.EndsWith("initdb.exe", StringComparison.Ordinal)).ShouldBe(1);
    }

    [Test]
    public async Task Failed_initdb_leaves_no_cluster_and_the_next_run_installs()
    {
        _runner.Behaviour = (fileName, arguments) =>
        {
            FakeInitdb(fileName, arguments);
            throw new AtriumToolException(AtriumExitCode.Error, "initdb failed");
        };
        await Should.ThrowAsync<AtriumToolException>(() => Run(Payload("1.0.0")));
        _runner.Behaviour = FakeInitdb;

        (await Run(Payload("1.0.0"))).ShouldBe(EnsureOutcome.Installed);
        _acl.Calls.Last(call => call.Path == _layout.PgData(19)).Spec.ShouldBe(Atrium.Tool.Postgres.ClusterInitializer.DataAcl);
    }

    [Test]
    public async Task Payload_swapped_after_verification_is_refused()
    {
        var payload = Payload("1.0.0");
        var swappedOnce = false;
        _acl.OnSetExclusive = path =>
        {
            if (swappedOnce || !path.StartsWith(_layout.VersionsRoot + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            {
                return;
            }

            swappedOnce = true;

            var swapped = Path.Combine(payload, "pgsql", "share", "postgres.bki");
            File.WriteAllText(swapped, "evil");
            var manifestPath = Path.Combine(payload, "payload.json");
            var manifest = JsonNode.Parse(File.ReadAllText(manifestPath))!;
            foreach (var file in manifest["files"]!.AsArray())
            {
                if (file!["path"]!.GetValue<string>() == "pgsql/share/postgres.bki")
                {
                    file["sha256"] = FakePayload.Sha256(swapped);
                }
            }

            File.WriteAllText(manifestPath, manifest.ToJsonString());
        };

        var failure = await Should.ThrowAsync<AtriumToolException>(() => Run(payload));

        failure.Code.ShouldBe(AtriumExitCode.Error);
        swappedOnce.ShouldBeTrue();
        _services.Log.ShouldBeEmpty();
        Directory.Exists(_layout.ProgramRoot("1.0.0")).ShouldBeFalse();
        Directory.EnumerateFileSystemEntries(_layout.VersionsRoot).ShouldBeEmpty();
    }

    [Test]
    public async Task Existing_version_folder_of_another_build_is_replaced()
    {
        await Run(Payload("1.0.0"));
        var rebuilt = Payload("1.0.0");
        File.WriteAllText(Path.Combine(rebuilt, "pgsql", "share", "postgres.bki"), "rebuilt");
        var manifestPath = Path.Combine(rebuilt, "payload.json");
        var manifest = JsonNode.Parse(File.ReadAllText(manifestPath))!;
        foreach (var file in manifest["files"]!.AsArray())
        {
            if (file!["path"]!.GetValue<string>() == "pgsql/share/postgres.bki")
            {
                file["sha256"] = FakePayload.Sha256(Path.Combine(rebuilt, "pgsql", "share", "postgres.bki"));
            }
        }

        File.WriteAllText(manifestPath, manifest.ToJsonString());

        await Run(rebuilt);

        File.ReadAllText(Path.Combine(_layout.ProgramRoot("1.0.0"), "pgsql", "share", "postgres.bki")).ShouldBe("rebuilt");
    }

    [Test]
    public async Task Planted_data_root_is_refused_before_the_registry_is_read()
    {
        await Run(Payload("1.0.0"));
        var registry = Store().Read()!;
        Store().Write(registry with { AtriumVersion = "99.0.0" });
        _acl.Untrusted = path => path == _layout.Root;

        var failure = await Should.ThrowAsync<AtriumToolException>(() => Run(Payload("1.0.0")));

        failure.Message.ShouldContain("untrusted");
        _output.ToString().ShouldNotContain("kept newer");
    }

    [Test]
    public async Task Pending_port_without_a_cluster_is_allocated_again()
    {
        _layout.Admin.ShouldNotBeNull();
        Directory.CreateDirectory(_layout.Admin);
        var id = Guid.NewGuid();
        new PendingInstall(id, 5580, CreatedDataDir: true).Write(_layout);
        _probe = new FakePortProbe(5580);
        _portOwner = "squatter";

        (await Run(Payload("1.0.0"))).ShouldBe(EnsureOutcome.Installed);

        Store().Read()!.Postgres.Port.ShouldBe(5581);
        Store().Read()!.InstallId.ShouldBe(id);
        File.Exists(Path.Combine(_layout.Admin, "install-pending.json")).ShouldBeFalse();
    }

    [Test]
    public async Task Failed_replacement_keeps_the_running_version()
    {
        var (bki, installed, rebuilt, rebuiltBki) = await InstallThenRebuildSameVersion();

        _acl.OnSetExclusive = path =>
        {
            if (Path.GetFileName(path).StartsWith(".staging-", StringComparison.Ordinal))
            {
                File.WriteAllText(rebuiltBki, "evil");
            }
        };
        _services.Log.Clear();

        await Should.ThrowAsync<AtriumToolException>(() => Run(rebuilt));

        File.ReadAllText(bki).ShouldBe(installed);
        _services.Log.ShouldNotContain("stop AtriumPostgres");
    }

    [Test]
    public async Task Staging_deleted_while_postgres_stops_restores_the_old_version_and_restarts_it()
    {
        var (bki, installed, rebuilt, _) = await InstallThenRebuildSameVersion();

        _services.OnStop = _ =>
        {
            foreach (var staging in Directory.GetDirectories(_layout.VersionsRoot, ".staging-*"))
            {
                Directory.Delete(staging, true);
            }
        };
        _services.Log.Clear();

        await Should.ThrowAsync<IOException>(() => Run(rebuilt));

        File.ReadAllText(bki).ShouldBe(installed);
        _services.Log.ShouldBe(["stop AtriumPostgres", "start AtriumPostgres"]);
        Directory.GetDirectories(_layout.VersionsRoot).ShouldBe([_layout.ProgramRoot("1.0.0")]);
    }

    [Test]
    public async Task Crash_after_the_data_folder_was_created_is_resumed_by_the_next_ensure()
    {
        _acl.OnSetExclusive = path =>
        {
            if (Path.GetFileName(path).StartsWith(".staging-", StringComparison.Ordinal))
            {
                throw new IOException("power loss");
            }
        };
        await Should.ThrowAsync<IOException>(() => Run(Payload("1.0.0")));
        PendingInstall.Read(_layout)!.CreatedDataDir.ShouldBeTrue();
        File.WriteAllText(Path.Combine(_layout.PgData(19), "PG_VERSION"), "19\n");
        _acl.OnSetExclusive = null;

        (await Run(Payload("1.0.0"))).ShouldBe(EnsureOutcome.Installed);

        MarkerId().ShouldBe(Store().Read()!.InstallId);
    }

    [Test]
    public async Task Crash_after_the_marker_grants_the_service_access_on_the_next_ensure()
    {
        await Run(Payload("1.0.0"));
        var registry = Store().Read()!;
        File.Delete(_layout.RegistryFile);
        new PendingInstall(registry.InstallId, registry.Postgres.Port, CreatedDataDir: true).Write(_layout);
        _acl.Calls.Clear();

        (await Run(Payload("1.0.0"))).ShouldBe(EnsureOutcome.Installed);

        MarkerId().ShouldBe(registry.InstallId);
        _acl.Calls.Last(call => call.Path == _layout.PgData(19)).Spec.ModifySids.ShouldBe([WellKnownSids.NetworkService]);
    }

    [Test]
    public async Task Cluster_left_half_created_by_a_crash_is_created_again()
    {
        Directory.CreateDirectory(_layout.Admin);
        var id = Guid.NewGuid();
        new PendingInstall(id, 5580, CreatedDataDir: true).Write(_layout);
        Directory.CreateDirectory(_layout.PgData(19));
        File.WriteAllText(Path.Combine(_layout.PgData(19), "PG_VERSION"), "19\n");

        (await Run(Payload("1.0.0"))).ShouldBe(EnsureOutcome.Installed);

        Store().Read()!.InstallId.ShouldBe(id);
    }

    [Test]
    public async Task Unmarked_cluster_without_a_pending_install_is_never_touched()
    {
        Directory.CreateDirectory(_layout.PgData(19));
        File.WriteAllText(Path.Combine(_layout.PgData(19), "PG_VERSION"), "19\n");

        await Should.ThrowAsync<AtriumToolException>(() => Run(Payload("1.0.0")));
        await Should.ThrowAsync<AtriumToolException>(() => Run(Payload("1.0.0")));

        File.Exists(Path.Combine(_layout.PgData(19), "PG_VERSION")).ShouldBeTrue();
    }

    [Test]
    public async Task Pending_install_that_found_an_unmarked_cluster_never_deletes_it()
    {
        Directory.CreateDirectory(_layout.Admin);
        new PendingInstall(Guid.NewGuid(), 5580, CreatedDataDir: false).Write(_layout);
        Directory.CreateDirectory(_layout.PgData(19));
        File.WriteAllText(Path.Combine(_layout.PgData(19), "PG_VERSION"), "19\n");

        await Should.ThrowAsync<AtriumToolException>(() => Run(Payload("1.0.0")));

        File.Exists(Path.Combine(_layout.PgData(19), "PG_VERSION")).ShouldBeTrue();
    }

    [Test]
    public async Task Leftover_aside_folders_are_swept()
    {
        await Run(Payload("1.0.0"));
        var leftover = Path.Combine(_layout.VersionsRoot, ".old-leftover");
        Directory.CreateDirectory(Path.Combine(leftover, "pgsql"));

        await Run(Payload("1.0.1"));

        Directory.Exists(leftover).ShouldBeFalse();
    }

    private async Task<(string Bki, string Installed, string Rebuilt, string RebuiltBki)> InstallThenRebuildSameVersion()
    {        await Run(Payload("1.0.0"));
        var bki = Path.Combine(_layout.ProgramRoot("1.0.0"), "pgsql", "share", "postgres.bki");
        var installed = File.ReadAllText(bki);
        var rebuilt = Payload("1.0.0");
        var rebuiltBki = Path.Combine(rebuilt, "pgsql", "share", "postgres.bki");
        File.WriteAllText(rebuiltBki, "rebuilt");
        SetHash(rebuilt, "pgsql/share/postgres.bki", FakePayload.Sha256(rebuiltBki));        return (bki, installed, rebuilt, rebuiltBki);
    }

    private static void SetHash(string payload, string relative, string sha256)
    {
        var manifestPath = Path.Combine(payload, "payload.json");
        var manifest = JsonNode.Parse(File.ReadAllText(manifestPath))!;
        foreach (var file in manifest["files"]!.AsArray())
        {
            if (file!["path"]!.GetValue<string>() == relative)
            {
                file["sha256"] = sha256;
            }
        }

        File.WriteAllText(manifestPath, manifest.ToJsonString());
    }

    private Guid MarkerId() =>
        System.Text.Json.JsonDocument.Parse(File.ReadAllText(Path.Combine(_layout.PgData(19), AtriumNames.ClusterMarkerFile)))
            .RootElement.GetProperty("installId").GetGuid();

    private RegistryStore Store() => new(_layout.Root, _log.For<RegistryStore>());

    private string Payload(string version)
    {
        var directory = Path.Combine(_root, "payload-" + version + "-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        FakePayload.Create(directory);
        var manifest = JsonNode.Parse(File.ReadAllText(Path.Combine(directory, "payload.json")))!;
        manifest["atriumVersion"] = version;
        File.WriteAllText(Path.Combine(directory, "payload.json"), manifest.ToJsonString());
        return directory;
    }

    private Task<EnsureOutcome> Run(
        string payload, string? language = null, string? appHint = null, bool allowLegacy = false, bool relabel = false, int? firstPortFree = null)
    {
        var platform = new EnsurePlatform(_services, _acl, _arp, _tasks, _events, _legacy, _probe, _ => _portOwner, new FakeSpeechProbe(), _urlScheme);
        var service = new EnsureService(
            _layout,
            Rid,
            platform,
            new Atrium.Tool.Postgres.ClusterInitializer(_runner, _acl, _log.Redactor, TimeProvider.System, _log.For<Atrium.Tool.Postgres.ClusterInitializer>(), "S-1-5-21-1-2-3-1001"),
            (_, _) => _admin,
            new LinuxProvisioningLock(Path.Combine(_root, "test.lock")),
            Store(),
            DisplayNameTable.Load(),
            _log.Redactor,
            _output,
            _log.For<EnsureService>());
        return service.RunAsync(new EnsureOptions(payload, language, appHint, allowLegacy, relabel), CancellationToken.None);
    }

    private ProcessResult FakeInitdb(string fileName, IReadOnlyList<string> arguments)
    {
        var dataDir = arguments[arguments.ToList().IndexOf("-D") + 1];
        File.WriteAllText(Path.Combine(dataDir, "PG_VERSION"), "19\n");
        File.WriteAllText(Path.Combine(dataDir, "postgresql.conf"), "#port = 5432\n");
        File.WriteAllText(Path.Combine(dataDir, "pg_hba.conf"), string.Empty);
        return new ProcessResult(0, string.Empty, string.Empty);
    }
}

// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Paths;
using Atrium.Tool.Postgres;
using Atrium.Tool.Processes;
using Atrium.Tool.Tests.Support;
using Shouldly;

namespace Atrium.Tool.Tests.Postgres;

[TestFixture]
public class ClusterInitializerTests
{
    private const string InstallingUser = "S-1-5-21-1-2-3-1001";
    private static readonly Guid InstallId = Guid.Parse("6f1c2a0e-3b7d-4c55-9a1e-2d8f4b6c7e90");

    private string _root = null!;
    private WindowsAtriumLayout _layout = null!;
    private FakeProcessRunner _runner = null!;
    private FakeAclWriter _acl = null!;
    private TestLog _log = null!;
    private string? _passwordSeenByInitdb;

    private string DataDir => _layout.PgData(AtriumDefaults.PostgresMajor);

    private string BinDir => Path.Combine(_root, "program", "pgsql", "bin");

    [SetUp]
    public void SetUp()
    {
        _root = Directory.CreateTempSubdirectory().FullName;
        _layout = new WindowsAtriumLayout(Path.Combine(_root, "data"), Path.Combine(_root, "program"));
        _runner = new FakeProcessRunner { Behaviour = FakeInitdb };
        _acl = new FakeAclWriter();
        _log = new TestLog();
        _passwordSeenByInitdb = null;
    }

    [TearDown]
    public void TearDown()
    {
        _log.Dispose();
        Directory.Delete(_root, true);
    }

    [Test]
    public void New_cluster_is_initialised_with_marker_written_last()
    {
        var marker = Create().InitializeIfMissing(_layout, BinDir, 5580, InstallId);

        marker.InstallId.ShouldBe(InstallId);
        marker.Major.ShouldBe(AtriumDefaults.PostgresMajor);
        ClusterMarker.CheckOwnership(DataDir, InstallId).ShouldBe(marker);
        _runner.Calls.ShouldHaveSingleItem().FileName.ShouldBe(Path.Combine(BinDir, "initdb.exe"));
    }

    [Test]
    public void Initdb_gets_the_superuser_and_a_password_file_never_the_password()
    {
        Create().InitializeIfMissing(_layout, BinDir, 5580, InstallId);

        var arguments = _runner.Calls.Single().Arguments;
        arguments.ShouldContain("-U");
        arguments.ShouldContain(AtriumNames.AdminRole);
        arguments.ShouldContain("--auth=scram-sha-256");
        arguments.ShouldContain(argument => argument.StartsWith("--pwfile=", StringComparison.Ordinal));
        _passwordSeenByInitdb.ShouldNotBeNullOrWhiteSpace();
        arguments.ShouldAllBe(argument => !argument.Contains(_passwordSeenByInitdb!));
    }

    [Test]
    public void Superuser_password_is_kept_in_the_admin_folder_and_the_password_folder_is_gone()
    {
        Create().InitializeIfMissing(_layout, BinDir, 5580, InstallId);

        File.ReadAllText(Path.Combine(_layout.Admin, AtriumPaths.PgSuperuserFile)).ShouldBe(_passwordSeenByInitdb);
        Directory.EnumerateDirectories(_layout.Admin).ShouldBeEmpty();
    }

    [Test]
    public void Password_folder_is_only_for_system_and_the_installing_account()
    {
        Create().InitializeIfMissing(_layout, BinDir, 5580, InstallId);

        var passwordFolder = _acl.Calls.Single(call => Path.GetFileName(call.Path).StartsWith("initdb-", StringComparison.Ordinal));
        passwordFolder.Spec.FullControlSids.ShouldBe([WellKnownSids.LocalSystem, InstallingUser], ignoreOrder: true);
        passwordFolder.Spec.ModifySids.ShouldBeEmpty();
        passwordFolder.Spec.ReadSids.ShouldBeEmpty();
    }

    [Test]
    public void Data_folder_ends_with_network_service_modify_and_without_the_installing_account()
    {
        var initializer = Create();
        initializer.InitializeIfMissing(_layout, BinDir, 5580, InstallId);
        initializer.GrantServiceAccess(_layout);

        var final = _acl.Calls.Last(call => call.Path == DataDir).Spec;
        final.ModifySids.ShouldBe([WellKnownSids.NetworkService]);
        final.FullControlSids.ShouldNotContain(InstallingUser);
        _acl.Calls.Where(call => call.Path == DataDir).ShouldContain(call => call.Spec.FullControlSids.Contains(InstallingUser));
    }

    [Test]
    public void Network_service_gets_access_only_after_the_cluster_is_complete()
    {
        var initializer = Create();
        initializer.CreateDataDirIfMissing(_layout).ShouldBeTrue();
        initializer.InitializeIfMissing(_layout, BinDir, 5580, InstallId);

        _acl.Calls.Where(call => call.Path == DataDir).ShouldAllBe(call => call.Spec.ModifySids.Count == 0);
        File.Exists(Path.Combine(DataDir, AtriumNames.ClusterMarkerFile)).ShouldBeTrue();

        initializer.GrantServiceAccess(_layout);

        _acl.Calls.Last(call => call.Path == DataDir).Spec.ModifySids.ShouldBe([WellKnownSids.NetworkService]);
    }

    [Test]
    [Platform("Win")]
    public void Discard_removes_a_planted_junction_without_following_it()
    {
        Directory.CreateDirectory(DataDir);
        var outside = Directory.CreateDirectory(Path.Combine(Path.GetDirectoryName(DataDir)!, "outside")).FullName;
        File.WriteAllText(Path.Combine(outside, "keep.txt"), "keep");
        var junction = Path.Combine(DataDir, "planted");
        using (var mklink = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", $"/c mklink /J \"{junction}\" \"{outside}\"")
        {
            RedirectStandardOutput = true,
            UseShellExecute = false,
        })!)
        {
            mklink.WaitForExit();
            mklink.ExitCode.ShouldBe(0);
        }

        Create().DiscardIncompleteDataDir(_layout);

        Directory.Exists(DataDir).ShouldBeFalse();
        File.ReadAllText(Path.Combine(outside, "keep.txt")).ShouldBe("keep");
    }

    [Test]
    public void Discard_keeps_a_marked_folder_and_removes_an_unmarked_one()
    {
        var initializer = Create();
        initializer.InitializeIfMissing(_layout, BinDir, 5580, InstallId);
        initializer.DiscardIncompleteDataDir(_layout);
        Directory.Exists(DataDir).ShouldBeTrue();

        File.Delete(Path.Combine(DataDir, AtriumNames.ClusterMarkerFile));
        initializer.DiscardIncompleteDataDir(_layout);

        Directory.Exists(DataDir).ShouldBeFalse();
    }

    [Test]
    public void Data_and_password_folders_get_a_high_integrity_label_before_initdb()
    {
        List<string>? eventsAtInitdb = null;
        _runner.Behaviour = (fileName, arguments) =>
        {
            eventsAtInitdb = [.. _acl.Events];
            return FakeInitdb(fileName, arguments);
        };

        Create().InitializeIfMissing(_layout, BinDir, 5580, InstallId);

        eventsAtInitdb.ShouldNotBeNull();
        eventsAtInitdb.ShouldContain("label-nwnr " + DataDir);
        eventsAtInitdb.IndexOf("label-nwnr " + DataDir).ShouldBeLessThan(eventsAtInitdb.LastIndexOf("set " + DataDir));
        eventsAtInitdb.ShouldContain(e => e.StartsWith("label-nwnr " + Path.Combine(_layout.Admin, "initdb-"), StringComparison.Ordinal));
    }

    [Test]
    public void Tree_is_reset_after_the_final_data_acl()
    {
        Create().InitializeIfMissing(_layout, BinDir, 5580, InstallId);

        var events = _acl.Events;
        events.IndexOf("reset " + DataDir).ShouldBeGreaterThan(events.LastIndexOf("set " + DataDir));
    }

    [Test]
    public void Auto_conf_left_by_anyone_during_initdb_is_rewritten()
    {
        _runner.Behaviour = (fileName, arguments) =>
        {
            var result = FakeInitdb(fileName, arguments);
            File.WriteAllText(Path.Combine(DataDir, "postgresql.auto.conf"), "shared_preload_libraries = 'evil'\n");
            return result;
        };

        Create().InitializeIfMissing(_layout, BinDir, 5580, InstallId);

        File.ReadAllText(Path.Combine(DataDir, "postgresql.auto.conf")).ShouldNotContain("evil");
    }

    [Test]
    public void Configuration_listens_on_loopback_and_the_port_with_scram()
    {
        Create().InitializeIfMissing(_layout, BinDir, 5583, InstallId);

        var conf = File.ReadAllText(Path.Combine(DataDir, "postgresql.conf"));
        conf.ShouldContain("port = 5583");
        conf.ShouldContain("listen_addresses = '127.0.0.1'");
        conf.ShouldContain("password_encryption = scram-sha-256");
        var hba = File.ReadAllText(Path.Combine(DataDir, "pg_hba.conf"));
        hba.ShouldContain("host postgres atrium_admin 127.0.0.1/32 scram-sha-256");
        hba.ShouldNotContain(" all ");
    }

    [Test]
    public void Admin_password_never_appears_in_log()
    {
        Create().InitializeIfMissing(_layout, BinDir, 5580, InstallId);

        _log.Sink.Records.ShouldNotBeEmpty();
        _log.Sink.AllText.ShouldNotContain(_passwordSeenByInitdb!);
    }

    [Test]
    public void Existing_own_cluster_is_not_touched()
    {
        Create().InitializeIfMissing(_layout, BinDir, 5580, InstallId);
        var version = Path.Combine(DataDir, "PG_VERSION");
        var stamp = File.GetLastWriteTimeUtc(version);
        _runner.Calls.Clear();
        _acl.Calls.Clear();

        Create().InitializeIfMissing(_layout, BinDir, 5580, InstallId);

        _runner.Calls.ShouldBeEmpty();
        _acl.Calls.ShouldBeEmpty();
        File.GetLastWriteTimeUtc(version).ShouldBe(stamp);
    }

    [Test]
    public void Failed_initdb_leaves_no_marker_and_no_password_folder()
    {
        _runner.Behaviour = (_, _) => throw new AtriumToolException(AtriumExitCode.Error, "initdb failed");

        Should.Throw<AtriumToolException>(() => Create().InitializeIfMissing(_layout, BinDir, 5580, InstallId));

        File.Exists(Path.Combine(DataDir, AtriumNames.ClusterMarkerFile)).ShouldBeFalse();
        Directory.EnumerateDirectories(_layout.Admin).ShouldBeEmpty();
    }

    private ClusterInitializer Create() =>
        new(_runner, _acl, _log.Redactor, TimeProvider.System, _log.For<ClusterInitializer>(), InstallingUser);

    private ProcessResult FakeInitdb(string fileName, IReadOnlyList<string> arguments)
    {
        var passwordFile = arguments.Single(argument => argument.StartsWith("--pwfile=", StringComparison.Ordinal))["--pwfile=".Length..];
        _passwordSeenByInitdb = File.ReadAllText(passwordFile);
        var dataDir = arguments[arguments.ToList().IndexOf("-D") + 1];
        File.WriteAllText(Path.Combine(dataDir, "PG_VERSION"), "19\n");
        File.WriteAllText(Path.Combine(dataDir, "postgresql.conf"), "#port = 5432\n");
        File.WriteAllText(Path.Combine(dataDir, "pg_hba.conf"), "host all all 127.0.0.1/32 scram-sha-256\n");
        return new ProcessResult(0, "ok", string.Empty);
    }
}

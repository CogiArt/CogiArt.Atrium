// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Diagnostics;
using Atrium.Tool.Cli;
using Atrium.Tool.Paths;
using Atrium.Tool.Platform.Linux;
using Atrium.Tool.Processes;
using Atrium.Tool.Tests.Support;
using Shouldly;

namespace Atrium.Tool.Tests.Linux;

[TestFixture]
public class LinuxClusterProvisionerTests
{
    private static readonly Guid Install = Guid.Parse("6f9619ff-8b86-d011-b42d-00cf4fc964ff");

    private string _root = null!;
    private LinuxAtriumLayout _layout = null!;
    private FakeProcessRunner _runner = null!;
    private FakeSystemd _systemd = null!;
    private TestLog _log = null!;

    [SetUp]
    public void SetUp()
    {
        _root = Directory.CreateTempSubdirectory().FullName;
        _layout = new LinuxAtriumLayout(Path.Combine(_root, "etc-atrium"), Path.Combine(_root, "var-atrium"), Path.Combine(_root, "usr-atrium"), Path.Combine(_root, "pgdata"), Path.Combine(_root, "lock", "atrium.lock"));
        _runner = new FakeProcessRunner();
        _systemd = new FakeSystemd();
        _log = new TestLog();
        _runner.Behaviour = (file, _) =>
        {
            if (file == "pg_createcluster")
            {
                Directory.CreateDirectory(_layout.PgData(19));
                File.WriteAllText(Path.Combine(_layout.PgData(19), "PG_VERSION"), "19");
                Directory.CreateDirectory(Provisioner().ConfigDir(19));
                File.WriteAllText(Path.Combine(Provisioner().ConfigDir(19), "postgresql.conf"), "# stock\n");
            }

            return new ProcessResult(0, string.Empty, string.Empty);
        };
    }

    [TearDown]
    public void TearDown()
    {
        _log.Dispose();
        Directory.Delete(_root, true);
    }

    [Test]
    public void First_run_creates_the_own_cluster_manual_start_on_the_chosen_port_and_never_touches_main()
    {
        var created = Provisioner().EnsureCluster(Install, 5581, "Atrium Database");

        created.ShouldBeTrue();
        var create = _runner.Calls.Single(call => call.FileName == "pg_createcluster");
        string.Join(' ', create.Arguments).ShouldBe("19 atrium --start-conf manual --port 5581");
        _runner.Calls.SelectMany(call => call.Arguments).ShouldNotContain("main");
        File.ReadAllText(Path.Combine(Provisioner().ConfigDir(19), "postgresql.conf")).ShouldContain("port = 5581");
        File.ReadAllText(Path.Combine(Provisioner().ConfigDir(19), "pg_hba.conf")).ShouldContain("local all all reject");
        File.ReadAllText(Path.Combine(Provisioner().ConfigDir(19), "pg_ident.conf")).ShouldContain("atrium root atrium_backup");
        File.Exists(Path.Combine(_layout.PgData(19), "atrium-cluster.json")).ShouldBeTrue();
        _systemd.Units.ShouldContainKey("atrium-postgres.service");
        _systemd.Enabled.ShouldContain("atrium-postgres.service");
    }

    [Test]
    [Platform("Linux")]
    public void Access_files_get_their_mode_on_the_new_file_and_their_owner_without_following_links()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        Provisioner().EnsureCluster(Install, 5581, "Atrium Database");

        File.GetUnixFileMode(Path.Combine(Provisioner().ConfigDir(19), "pg_hba.conf")).ShouldBe(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead);
        _runner.Calls.ShouldNotContain(call => call.FileName == "chmod");
        _runner.Calls.Where(call => call.FileName == "chown").ShouldAllBe(call => call.Arguments[0] == "-h");
    }

    [Test]
    public void Second_run_is_a_repair_that_creates_nothing()
    {
        Provisioner().EnsureCluster(Install, 5581, "Atrium Database");
        _runner.Calls.Clear();

        Provisioner().EnsureCluster(Install, 5581, "Atrium Database").ShouldBeFalse();

        _runner.Calls.ShouldNotContain(call => call.FileName == "pg_createcluster");
    }

    [Test]
    public void A_foreign_data_folder_is_refused_and_untouched()
    {
        Directory.CreateDirectory(_layout.PgData(19));
        File.WriteAllText(Path.Combine(_layout.PgData(19), "PG_VERSION"), "19");

        Should.Throw<AtriumToolException>(() => Provisioner().EnsureCluster(Install, 5581, "x"));

        _runner.Calls.ShouldBeEmpty();
        _systemd.Units.ShouldBeEmpty();
    }

    [Test]
    public void A_configuration_folder_without_data_is_refused()
    {
        Directory.CreateDirectory(Provisioner().ConfigDir(19));

        Should.Throw<AtriumToolException>(() => Provisioner().EnsureCluster(Install, 5581, "x"));

        _runner.Calls.ShouldBeEmpty();
    }

    [Test]
    public void A_linked_data_root_gets_its_cluster_and_marker_and_a_repair_run_works()
    {
        var disk = Directory.CreateDirectory(Path.Combine(_root, "other-disk")).FullName;
        var link = _layout.PgDataRoot;
        Link(link, disk);
        try
        {
            Provisioner().EnsureCluster(Install, 5581, "x").ShouldBeTrue();

            File.Exists(Path.Combine(_layout.PgData(19), "atrium-cluster.json")).ShouldBeTrue();
            Provisioner().EnsureCluster(Install, 5581, "x").ShouldBeFalse();
        }
        finally
        {
            Directory.Delete(link);
        }
    }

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

    [Test]
    public void Apps_are_written_into_hba_and_ident()
    {
        Provisioner().EnsureCluster(Install, 5581, "x");

        Provisioner().WriteAccessFiles([("dictor-svc", "dictor", "dictor")]);

        File.ReadAllText(Path.Combine(Provisioner().ConfigDir(19), "pg_hba.conf")).ShouldContain("local dictor dictor peer map=atrium");
        File.ReadAllText(Path.Combine(Provisioner().ConfigDir(19), "pg_ident.conf")).ShouldContain("atrium dictor-svc dictor");
    }

    private LinuxClusterProvisioner Provisioner() =>
        new(_layout, _runner, _systemd, TimeProvider.System, _log.For<LinuxClusterProvisioner>(), Path.Combine(_root, "etc-postgresql"), Path.Combine(_root, "usr-postgresql"));
}

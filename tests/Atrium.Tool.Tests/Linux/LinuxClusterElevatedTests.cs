// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Constants;
using Atrium.Tool.Paths;
using Atrium.Tool.Platform.Linux;
using Atrium.Tool.Processes;
using Atrium.Tool.Tests.Support;
using Shouldly;

namespace Atrium.Tool.Tests.Linux;

[TestFixture]
[Category(LinuxCategory)]
[Platform("Linux")]
[NonParallelizable]
public class LinuxClusterElevatedTests
{
    public const string LinuxCategory = "LinuxElevated";
    private const int Port = 5581;
    private const string Socket = "/var/run/postgresql";
    private static readonly TimeSpan Wait = TimeSpan.FromMinutes(2);

    private TestLog _log = null!;
    private ProcessRunner _runner = null!;
    private SystemdManager _systemd = null!;

    [SetUp]
    public void SetUp()
    {
        if (Environment.GetEnvironmentVariable("ATRIUM_IT") != "1" || Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true" || !Environment.IsPrivilegedProcess)
        {
            Assert.Ignore($"Linux elevated tests run only as root on a disposable CI runner with ATRIUM_IT=1 (privileged: {Environment.IsPrivilegedProcess}, ATRIUM_IT: {Environment.GetEnvironmentVariable("ATRIUM_IT")}, GITHUB_ACTIONS: {Environment.GetEnvironmentVariable("GITHUB_ACTIONS")}).");
        }

        _log = new TestLog();
        _runner = new ProcessRunner(_log.For<ProcessRunner>());
        _systemd = new SystemdManager(_runner, SystemdManager.ProductionUnitFolder);
    }

    [TearDown]
    public void TearDown()
    {
        if (_runner is null)
        {
            return;
        }

        _runner.Run("systemctl", ["disable", "--now", AtriumNames.PostgresUnitName], Wait);
        _runner.Run("pg_dropcluster", ["--stop", "19", AtriumNames.LinuxClusterName], Wait);
        _systemd.RemoveUnit(AtriumNames.PostgresUnitName);
        _log.Dispose();
    }

    [Test]
    public void Own_cluster_starts_next_to_main_and_root_reaches_it_by_peer()
    {
        var before = _runner.Run("pg_lsclusters", ["--no-header"], Wait).Output;
        before.ShouldContain("main");
        var provisioner = new LinuxClusterProvisioner(LinuxAtriumLayout.Production(), _runner, _systemd, TimeProvider.System, _log.For<LinuxClusterProvisioner>());

        provisioner.EnsureCluster(Guid.NewGuid(), Port, "Atrium Database").ShouldBeTrue();
        _systemd.Start(AtriumNames.PostgresUnitName);

        Ready().ShouldBeTrue();
        var answer = _runner.Run("psql", ["-h", Socket, "-p", Port.ToString(), "-U", "postgres", "-d", "postgres", "-At", "-c", "select 1"], Wait);
        answer.ExitCode.ShouldBe(0, answer.Error);
        answer.Output.Trim().ShouldBe("1");
        LinuxRoleBootstrap.EnsureBackupRoleAsync(new SocketPostgresAdmin(Port), CancellationToken.None).GetAwaiter().GetResult();
        var backup = _runner.Run("psql", ["-h", Socket, "-p", Port.ToString(), "-U", AtriumNames.BackupRole, "-d", "postgres", "-At", "-c", "select pg_has_role(current_user, 'pg_read_all_data', 'member')"], Wait);
        backup.ExitCode.ShouldBe(0, backup.Error);
        backup.Output.Trim().ShouldBe("t");
        var stranger = Should.Throw<Atrium.Tool.Cli.AtriumToolException>(
            () => _runner.Run("runuser", ["-u", "nobody", "--", "psql", "-h", Socket, "-p", Port.ToString(), "-U", AtriumNames.BackupRole, "-d", "postgres", "-c", "select 1"], Wait));
        stranger.Message.ShouldContain("FATAL");
        var after = _runner.Run("pg_lsclusters", ["--no-header"], Wait).Output;
        after.ShouldContain("main");
        after.ShouldContain(AtriumNames.LinuxClusterName);
        MainLine(after).ShouldBe(MainLine(before));
    }

    private static string MainLine(string clusters) =>
        string.Join(' ', clusters.Split('\n').Single(line => line.Contains(" main ", StringComparison.Ordinal)).Split(' ', StringSplitOptions.RemoveEmptyEntries));

    private bool Ready()
    {
        var deadline = DateTime.UtcNow + Wait;
        while (DateTime.UtcNow < deadline)
        {
            try
            {
                if (_runner.Run("pg_isready", ["-h", Socket, "-p", Port.ToString()], Wait).ExitCode == 0)
                {
                    return true;
                }
            }
            catch (Atrium.Tool.Cli.AtriumToolException)
            {
            }

            Thread.Sleep(TimeSpan.FromSeconds(1));
        }

        return false;
    }
}

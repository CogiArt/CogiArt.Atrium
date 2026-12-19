// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Registry;
using Atrium.Tool.Status;
using Atrium.Tool.Tests.Support;
using Atrium.Tool.Tests.Logging;
using Shouldly;

namespace Atrium.Tool.Tests.Status;

[TestFixture]
public class StatusServiceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 18, 12, 0, 0, TimeSpan.Zero);

    private string _directory = null!;
    private TestLog _log = null!;

    [SetUp]
    public void SetUp()
    {
        _directory = Directory.CreateTempSubdirectory().FullName;
        _log = new TestLog();
    }

    [TearDown]
    public void TearDown()
    {
        _log.Dispose();
        Directory.Delete(_directory, true);
    }

    [Test]
    public void Public_status_contains_no_admin_paths()
    {
        var registry = Write(Sample());

        var json = StatusPrinter.Json(Service(healthy: true).Report(publicOnly: true));

        json.ShouldNotContain(registry.InstallId.ToString());
        json.ShouldNotContain(registry.Postgres.DataDir.Replace("\\", "\\\\", StringComparison.Ordinal));
        json.ShouldNotContain("admin", Case.Insensitive);
        json.ShouldNotContain("installId");
        json.ShouldContain("\"port\":5580");
        json.ShouldContain("\"state\":\"healthy\"");
        json.ShouldContain("\"recoveryKeyState\":\"missing\"");
    }

    [Test]
    public void Full_status_contains_install_id_and_data_dir()
    {
        var registry = Write(Sample());

        var report = Service(healthy: true).Report(publicOnly: false);

        report.InstallId.ShouldBe(registry.InstallId);
        report.DataDir.ShouldBe(registry.Postgres.DataDir);
    }

    [TestCase(25, false)]
    [TestCase(27, true)]
    public void Stale_after_26_hours(int hoursAgo, bool stale)
    {
        Write(Sample() with { Backup = Sample().Backup with { LastNightlySuccess = Now.AddHours(-hoursAgo) } });

        Service(healthy: true).Report(publicOnly: true).Nightly.Stale.ShouldBe(stale);
    }

    [Test]
    public void Never_run_nightly_is_stale_only_when_an_app_is_older_than_26_hours()
    {
        var registry = Sample();
        Write(registry with { Apps = [registry.Apps[0] with { RegisteredAt = Now.AddHours(-2) }] });
        Service(healthy: true).Report(publicOnly: true).Nightly.Stale.ShouldBeFalse();

        Write(registry with { Apps = [registry.Apps[0] with { RegisteredAt = Now.AddHours(-30) }] });
        Service(healthy: true).Report(publicOnly: true).Nightly.Stale.ShouldBeTrue();
    }

    [Test]
    public void Unhealthy_postgres_exits_8()
    {
        Write(Sample());
        var service = Service(healthy: false);

        var report = service.Report(publicOnly: true);

        report.Postgres.State.ShouldBe(ServiceState.Unhealthy);
        StatusService.ExitCodeOf(report).ShouldBe(AtriumExitCode.Unhealthy);
    }

    [Test]
    public void Healthy_status_with_a_recovery_key_exits_0()
    {
        var sample = Sample();
        Write(sample with { Backup = sample.Backup with { RecoveryKey = new RecoveryKeyInfo(RecoveryKeyState.Confirmed, "AAAA-BBBB", "key") } });

        StatusService.ExitCodeOf(Service(healthy: true).Report(publicOnly: true)).ShouldBe(AtriumExitCode.Ok);
    }

    [Test]
    public void Healthy_status_without_a_recovery_key_exits_12_and_says_so()
    {
        Write(Sample());
        var report = Service(healthy: true).Report(publicOnly: true);

        StatusService.ExitCodeOf(report).ShouldBe(AtriumExitCode.RecoveryKeyMissing);
        StatusPrinter.Table(report).ShouldContain("no recovery key yet");
    }

    [Test]
    public void Unhealthy_wins_over_a_missing_recovery_key()
    {
        Write(Sample());

        StatusService.ExitCodeOf(Service(healthy: false).Report(publicOnly: true)).ShouldBe(AtriumExitCode.Unhealthy);
    }

    [Test]
    public void Missing_or_removed_registry_is_not_installed_exit_1()
    {
        Should.Throw<AtriumToolException>(() => Service(healthy: true).Report(publicOnly: true)).Code.ShouldBe(AtriumExitCode.Error);

        Write(Sample() with { Removed = true });
        Should.Throw<AtriumToolException>(() => Service(healthy: true).Report(publicOnly: true)).Code.ShouldBe(AtriumExitCode.Error);
    }

    [Test]
    public void Table_shows_version_port_state_and_apps()
    {
        Write(Sample());

        var table = StatusPrinter.Table(Service(healthy: true).Report(publicOnly: true));

        table.ShouldContain("0.1.0");
        table.ShouldContain("5580");
        table.ShouldContain("healthy");
        table.ShouldContain("pennino");
    }

    [Test]
    public void Speech_block_shows_state_port_version_and_models_without_paths_or_keys()
    {
        Write(Sample() with { Stt = new SttSection("1.3.0", 5575, "http://127.0.0.1:5575/") });
        var time = new FixedTimeProvider(Now, TimeZoneInfo.Utc);
        var service = new StatusService(new RegistryStore(_directory, _log.For<RegistryStore>()), _ => true, time, _ => false, () => ["parakeet-tdt-0.6b-v3-int8"]);

        var report = service.Report(publicOnly: true);

        report.Stt!.State.ShouldBe(ServiceState.Unhealthy);
        report.Stt.Port.ShouldBe(5575);
        report.Stt.Version.ShouldBe("1.3.0");
        report.Stt.Models.ShouldBe(["parakeet-tdt-0.6b-v3-int8"]);
        StatusService.ExitCodeOf(report).ShouldBe(AtriumExitCode.Unhealthy);
        var json = StatusPrinter.Json(report);
        json.ShouldContain("parakeet-tdt-0.6b-v3-int8");
        json.ShouldNotContain("stt-models");
        StatusPrinter.Table(report).ShouldContain("Models      parakeet-tdt-0.6b-v3-int8");
    }

    [Test]
    public void No_speech_block_when_speech_is_not_installed()
    {
        Write(Sample());

        Service(healthy: true).Report(publicOnly: true).Stt.ShouldBeNull();
    }

    private StatusService Service(bool healthy)
    {
        var time = new FixedTimeProvider(Now, TimeZoneInfo.Utc);
        return new StatusService(new RegistryStore(_directory, _log.For<RegistryStore>()), _ => healthy, time);
    }

    private AtriumRegistry Write(AtriumRegistry registry)
    {
        new RegistryStore(_directory, _log.For<RegistryStore>()).Write(registry);
        return registry;
    }

    private static AtriumRegistry Sample() => new(
        AtriumDefaults.RegistrySchemaVersion,
        "0.1.0",
        Guid.Parse("6f9619ff-8b86-d011-b42d-00cf4fc964ff"),
        new PostgresSection(19, "19.0", 5580, @"C:\ProgramData\Atrium\pgdata\19", []),
        null,
        [new AppEntry("pennino", null, "1.0.0", "pennino", "pennino", "Pennino", @"NT SERVICE\Pennino", "pennino", [], Now.AddDays(-3), "0.1.0")],
        [],
        new BackupSection(@"C:\ProgramData\Atrium\backups", 14, new RecoveryKeyInfo(RecoveryKeyState.Missing)));
}

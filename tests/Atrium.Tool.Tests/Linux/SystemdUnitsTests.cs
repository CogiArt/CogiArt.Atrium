// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Platform.Linux;
using Shouldly;

namespace Atrium.Tool.Tests.Linux;

[TestFixture]
public class SystemdUnitsTests
{
    [Test]
    public void Postgres_unit_runs_the_own_cluster_as_postgres_and_never_the_distribution_unit()
    {
        var unit = SystemdUnits.PostgresService("Atrium Datenbank", "/usr/lib/postgresql/19/bin", "/var/lib/postgresql/19/atrium", "/etc/postgresql/19/atrium/postgresql.conf");

        unit.ShouldContain("Description=Atrium Datenbank");
        unit.ShouldContain("User=postgres");
        unit.ShouldContain("ExecStart=\"/usr/lib/postgresql/19/bin/postgres\" -D \"/var/lib/postgresql/19/atrium\" -c config_file=\"/etc/postgresql/19/atrium/postgresql.conf\"");
        unit.ShouldNotContain("postgresql@");
        unit.ShouldNotContain("\r");
    }

    [Test]
    public void Speech_unit_reads_its_keys_from_the_root_only_file_and_is_sandboxed()
    {
        var unit = SystemdUnits.SpeechService("Atrium Speech", "/usr/lib/atrium/versions/1.0.0/stt/Klacks.Stt", "/etc/atrium/admin", "/var/lib/atrium/speech");

        unit.ShouldContain("User=atrium-speech");
        unit.ShouldContain("EnvironmentFile=/etc/atrium/admin/speech.env");
        unit.ShouldContain("After=network.target atrium-postgres.service");
        unit.ShouldContain("NoNewPrivileges=true");
        unit.ShouldContain("ProtectSystem=strict");
        unit.ShouldContain("ReadWritePaths=\"/var/lib/atrium/speech\"");
    }

    [Test]
    public void Backup_service_is_oneshot_and_timer_is_persistent_with_random_delay()
    {
        var service = SystemdUnits.BackupService("Atrium backup", "/usr/lib/atrium/atrium");
        var timer = SystemdUnits.BackupTimer("Atrium nightly backup");

        service.ShouldContain("Type=oneshot");
        service.ShouldContain("NoNewPrivileges=true");
        service.ShouldContain("ProtectHome=true");
        service.ShouldContain("ExecStart=\"/usr/lib/atrium/atrium\" backup --all --reason nightly");
        timer.ShouldContain("OnCalendar=*-*-* 02:10:00");
        timer.ShouldContain("RandomizedDelaySec=40min");
        timer.ShouldContain("Persistent=true");
    }

    [TestCase("a\"b")]
    [TestCase("a\nb")]
    [TestCase("100%")]
    public void A_path_that_cannot_be_written_safely_is_refused(string path)
    {
        Should.Throw<ArgumentException>(() => SystemdUnits.BackupService("x", path));
    }

    [Test]
    public void A_description_cannot_inject_another_line()
    {
        var unit = SystemdUnits.BackupTimer("Atrium\nExecStart=/bin/evil");

        unit.ShouldNotContain("\nExecStart=/bin/evil");
    }
}

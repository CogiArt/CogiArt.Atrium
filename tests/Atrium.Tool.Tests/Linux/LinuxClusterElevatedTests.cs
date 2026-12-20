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
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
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

        TryRun("systemctl", "disable", "--now", AtriumNames.PostgresUnitName);
        TryRun("systemctl", "disable", "--now", AtriumNames.BackupTimer);
        foreach (var unit in new[] { AtriumNames.BackupTimer, AtriumNames.BackupService })
        {
            if (_systemd.UnitExists(unit))
            {
                _systemd.RemoveUnit(unit);
            }
        }

        TryRun("pg_dropcluster", "--stop", "19", AtriumNames.LinuxClusterName);
        if (_systemd.UnitExists(AtriumNames.PostgresUnitName))
        {
            _systemd.RemoveUnit(AtriumNames.PostgresUnitName);
        }

        if (Directory.Exists(LinuxAtriumLayout.Production().Root))
        {
            Directory.Delete(LinuxAtriumLayout.Production().Root, true);
        }

        if (Directory.Exists(LinuxAtriumLayout.Production().BackupsRoot))
        {
            Directory.Delete(LinuxAtriumLayout.Production().BackupsRoot, true);
        }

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

    private void TryRun(string file, params string[] arguments)
    {
        try
        {
            _runner.Run(file, arguments, Wait);
        }
        catch (Atrium.Tool.Cli.AtriumToolException)
        {
        }
    }

    private static string MainLine(string clusters) =>
        string.Join(' ', clusters.Split('\n').Single(line => line.Contains(" main ", StringComparison.Ordinal)).Split(' ', StringSplitOptions.RemoveEmptyEntries));

    [Test]
    public async Task Ensure_installs_cluster_registry_and_backup_timer_and_a_second_run_repairs()
    {
        var layout = LinuxAtriumLayout.Production();
        EnsureService().RunAsync(CancellationToken.None).GetAwaiter().GetResult().ShouldBe(Atrium.Tool.Ensure.EnsureOutcome.Installed);

        var registryText = await File.ReadAllTextAsync(layout.RegistryFile);
        registryText.ShouldContain("\"port\": 5580");
        File.GetUnixFileMode(layout.RegistryFile).ShouldBe(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead);
        File.GetUnixFileMode(layout.Admin).ShouldBe(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        _systemd.IsActive(AtriumNames.PostgresUnitName).ShouldBeTrue();
        _systemd.IsActive(AtriumNames.BackupTimer).ShouldBeTrue();
        _runner.Run("pg_lsclusters", ["--no-header"], Wait).Output.ShouldContain(AtriumNames.LinuxClusterName);

        EnsureService().RunAsync(CancellationToken.None).GetAwaiter().GetResult().ShouldBe(Atrium.Tool.Ensure.EnsureOutcome.Repaired);
        (await File.ReadAllTextAsync(layout.RegistryFile)).ShouldContain("\"port\": 5580");
    }

    [Test]
    public void Two_apps_on_one_server_reach_only_their_own_database_and_secrets()
    {
        var envFolder = "/etc/atrium-test-apps";
        Directory.CreateDirectory(envFolder);
        foreach (var user in new[] { "distillsvc", "penninosvc" })
        {
            _runner.Run("useradd", ["--system", "--no-create-home", "--shell", "/usr/sbin/nologin", user], Wait);
        }

        try
        {
            EnsureService().RunAsync(CancellationToken.None).GetAwaiter().GetResult();
            var service = RegisterService();
            service.RunAsync(Atrium.Tool.Apps.AppId.Parse("distill"), "distillsvc", "distill", envFolder + "/distill.env", CancellationToken.None).GetAwaiter().GetResult();
            service.RunAsync(Atrium.Tool.Apps.AppId.Parse("pennino"), "penninosvc", "pennino", envFolder + "/pennino.env", CancellationToken.None).GetAwaiter().GetResult();

            Psql("distillsvc", "distill", "distill").ShouldBe("1");
            Psql("penninosvc", "pennino", "pennino").ShouldBe("1");
            Should.Throw<Atrium.Tool.Cli.AtriumToolException>(() => Psql("distillsvc", "distill", "pennino")).Message.ShouldContain("FATAL");
            Should.Throw<Atrium.Tool.Cli.AtriumToolException>(() => Psql("distillsvc", "pennino", "pennino")).Message.ShouldContain("FATAL");
            Should.Throw<Atrium.Tool.Cli.AtriumToolException>(() => Psql("penninosvc", "pennino", "distill")).Message.ShouldContain("FATAL");
            _runner.Run("runuser", ["-u", "distillsvc", "--", "cat", envFolder + "/distill.env"], Wait).Output.ShouldContain("Username=distill");
            Should.Throw<Atrium.Tool.Cli.AtriumToolException>(() => _runner.Run("runuser", ["-u", "penninosvc", "--", "cat", envFolder + "/distill.env"], Wait)).Message.ShouldContain("Permission denied");
            _runner.Run("stat", ["-c", "%a %U:%G", envFolder + "/distill.env"], Wait).Output.Trim().ShouldBe("640 root:distillsvc");
            var registry = File.ReadAllText(LinuxAtriumLayout.Production().RegistryFile);
            registry.ShouldContain("\"distill\"");
            registry.ShouldContain("\"pennino\"");
        }
        finally
        {
            Directory.Delete(envFolder, true);
            foreach (var user in new[] { "distillsvc", "penninosvc" })
            {
                TryRun("userdel", user);
            }
        }
    }

    [Test]
    public async Task Backup_of_one_app_writes_a_verified_encrypted_file_with_root_only_keys()
    {
        var envFolder = "/etc/atrium-test-apps";
        Directory.CreateDirectory(envFolder);
        _runner.Run("useradd", ["--system", "--no-create-home", "--shell", "/usr/sbin/nologin", "distillsvc"], Wait);
        try
        {
            EnsureService().RunAsync(CancellationToken.None).GetAwaiter().GetResult();
            RegisterService().RunAsync(Atrium.Tool.Apps.AppId.Parse("distill"), "distillsvc", "distill", envFolder + "/distill.env", CancellationToken.None).GetAwaiter().GetResult();
            _runner.Run("runuser", ["-u", "distillsvc", "--", "psql", "-h", Socket, "-p", "5580", "-U", "distill", "-d", "distill", "-c", "create table notes(id int, body text); insert into notes values (1, 'a'), (2, 'b')"], Wait);
            var layout = LinuxAtriumLayout.Production();

            try
            {
                await Atrium.Tool.Platform.Linux.LinuxBackupComposition.Create(layout, _log.Factory, _log.Redactor).RunAsync(null, Atrium.Tool.Backup.BackupReasons.PreAppUpdate, CancellationToken.None);
            }
            catch (Atrium.Tool.Cli.AtriumToolException failure)
            {
                throw new InvalidOperationException(failure.Message + "\n" + _log.Sink.AllText, failure);
            }

            var folder = layout.Backups(Atrium.Tool.Apps.AppId.Parse("distill"));
            var file = Directory.EnumerateFiles(folder, "*.atrbak").Single();
            new FileInfo(file).Length.ShouldBeGreaterThan(0);
            var index = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Path.Combine(folder, AtriumNames.BackupIndexFile)))!;
            index["backups"]!.AsArray().Count.ShouldBe(1);
            index["backups"]![0]!["verifyState"]!.GetValue<string>().ShouldBe("verified");
            File.GetUnixFileMode(layout.Admin).ShouldBe(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            foreach (var key in Directory.EnumerateFiles(layout.Admin, "*.key", SearchOption.AllDirectories))
            {
                File.GetUnixFileMode(key).ShouldBe(UnixFileMode.UserRead | UnixFileMode.UserWrite);
            }

            File.ReadAllBytes(file).AsSpan().IndexOf("notes"u8).ShouldBe(-1);
        }
        finally
        {
            Directory.Delete(envFolder, true);
            TryRun("userdel", "distillsvc");
        }
    }

    [Test]
    public async Task Restore_puts_the_backed_up_rows_back_and_keeps_the_old_database()
    {
        var envFolder = "/etc/atrium-test-apps";
        Directory.CreateDirectory(envFolder);
        _runner.Run("useradd", ["--system", "--no-create-home", "--shell", "/usr/sbin/nologin", "distillsvc"], Wait);
        try
        {
            EnsureService().RunAsync(CancellationToken.None).GetAwaiter().GetResult();
            var app = Atrium.Tool.Apps.AppId.Parse("distill");
            RegisterService().RunAsync(app, "distillsvc", "distill", envFolder + "/distill.env", CancellationToken.None).GetAwaiter().GetResult();
            Sql("distillsvc", "create table notes(id int, body text); insert into notes values (1, 'a'), (2, 'b')");
            var layout = LinuxAtriumLayout.Production();
            await Atrium.Tool.Platform.Linux.LinuxBackupComposition.Create(layout, _log.Factory, _log.Redactor).RunAsync(null, Atrium.Tool.Backup.BackupReasons.PreAppUpdate, CancellationToken.None);
            var file = Directory.EnumerateFiles(layout.Backups(app), "*.atrbak").Single();
            Sql("distillsvc", "delete from notes; insert into notes values (9, 'z')");

            var appMadeFile = Path.Combine(layout.Backups(app), Atrium.Tool.Constants.AtriumPaths.AppMadeFolder, Path.GetFileName(file));
            File.Copy(file, appMadeFile);
            var refused = await Should.ThrowAsync<Atrium.Tool.Cli.AtriumToolException>(() => Atrium.Tool.Platform.Linux.LinuxRestoreComposition.Create(layout, _log.Factory, _log.Redactor)
                .RunAsync(new Atrium.Tool.Restore.RestoreOptions(app, appMadeFile, false), null, CancellationToken.None));
            refused.Message.ShouldContain("--confirm-app-made");
            File.Delete(appMadeFile);

            await Atrium.Tool.Platform.Linux.LinuxRestoreComposition.Create(layout, _log.Factory, _log.Redactor)
                .RunAsync(new Atrium.Tool.Restore.RestoreOptions(app, file, false), null, CancellationToken.None);

            Psql("distillsvc", "distill", "distill", "select count(*) from notes where id in (1,2)").ShouldBe("2");
            Psql("distillsvc", "distill", "distill", "select count(*) from notes where id = 9").ShouldBe("0");
            _runner.Run("runuser", ["-u", "postgres", "--", "psql", "-p", "5580", "-At", "-c", "select count(*) from pg_database where datname like 'distill\\_prerestore\\_%'"], Wait).Output.Trim().ShouldBe("1");
        }
        finally
        {
            Directory.Delete(envFolder, true);
            TryRun("userdel", "distillsvc");
        }
    }

    [Test]
    public void Status_reports_the_cluster_as_answering_for_any_user_and_exit_8_when_it_is_stopped()
    {
        EnsureService().RunAsync(CancellationToken.None).GetAwaiter().GetResult();
        var options = new Atrium.Tool.Status.StatusOptions(true, true);

        using var log = new Atrium.Tool.Logging.AtriumLog(new Atrium.Tool.Logging.SecretRedactor(), [], TimeProvider.System);
        var output = new StringWriter();
        Atrium.Tool.Platform.Linux.LinuxStatusComposition.Run(options, log, output).ShouldBe((int)AtriumExitCode.RecoveryKeyMissing);
        output.ToString().ShouldContain("\"healthy\"");

        TryRun("systemctl", "stop", AtriumNames.PostgresUnitName);
        Atrium.Tool.Platform.Linux.LinuxStatusComposition.Run(options, log, new StringWriter()).ShouldBe((int)AtriumExitCode.Unhealthy);
    }

    [Test]
    public void Unregistering_one_app_keeps_the_other_running_and_retains_or_deletes_the_data()
    {
        var envFolder = "/etc/atrium-test-apps";
        Directory.CreateDirectory(envFolder);
        foreach (var user in new[] { "distillsvc", "penninosvc" })
        {
            _runner.Run("useradd", ["--system", "--no-create-home", "--shell", "/usr/sbin/nologin", user], Wait);
        }

        try
        {
            EnsureService().RunAsync(CancellationToken.None).GetAwaiter().GetResult();
            var service = RegisterService();
            var distill = Atrium.Tool.Apps.AppId.Parse("distill");
            var pennino = Atrium.Tool.Apps.AppId.Parse("pennino");
            service.RunAsync(distill, "distillsvc", "distill", envFolder + "/distill.env", CancellationToken.None).GetAwaiter().GetResult();
            service.RunAsync(pennino, "penninosvc", "pennino", envFolder + "/pennino.env", CancellationToken.None).GetAwaiter().GetResult();
            Psql("penninosvc", "pennino", "pennino", "create table t(id int); insert into t values (1)");

            UnregisterService().RunAsync(distill, false, CancellationToken.None).GetAwaiter().GetResult();

            Psql("penninosvc", "pennino", "pennino", "select count(*) from t").ShouldBe("1");
            Should.Throw<Atrium.Tool.Cli.AtriumToolException>(() => Psql("distillsvc", "distill", "distill", "select 1")).Message.ShouldContain("FATAL");
            File.Exists(envFolder + "/distill.env").ShouldBeFalse();
            File.Exists(envFolder + "/pennino.env").ShouldBeTrue();
            var retained = _runner.Run("runuser", ["-u", "postgres", "--", "psql", "-p", "5580", "-At", "-c", "select datname from pg_database where datname like 'distill\\_retained\\_%'"], Wait).Output.Trim();
            retained.ShouldNotBeEmpty();

            UnregisterService().RunAsync(pennino, true, CancellationToken.None).GetAwaiter().GetResult();

            _runner.Run("runuser", ["-u", "postgres", "--", "psql", "-p", "5580", "-At", "-c", "select count(*) from pg_database where datname = 'pennino'"], Wait).Output.Trim().ShouldBe("0");
            _runner.Run("runuser", ["-u", "postgres", "--", "psql", "-p", "5580", "-At", "-c", "select count(*) from pg_roles where rolname = 'pennino'"], Wait).Output.Trim().ShouldBe("0");
            Directory.Exists(LinuxAtriumLayout.Production().Backups(pennino)).ShouldBeTrue();
        }
        finally
        {
            Directory.Delete(envFolder, true);
            foreach (var user in new[] { "distillsvc", "penninosvc" })
            {
                TryRun("userdel", user);
            }
        }
    }

    [Test]
    public async Task Key_rings_are_private_per_app_and_each_backup_holds_only_its_own()
    {
        var envFolder = "/etc/atrium-test-apps";
        var keyFolder = "/etc/atrium-test-keys";
        Directory.CreateDirectory(envFolder);
        Directory.CreateDirectory(keyFolder);
        foreach (var user in new[] { "distillsvc", "penninosvc" })
        {
            _runner.Run("useradd", ["--system", "--no-create-home", "--shell", "/usr/sbin/nologin", user], Wait);
        }

        try
        {
            EnsureService().RunAsync(CancellationToken.None).GetAwaiter().GetResult();
            var service = RegisterService();
            var distill = Atrium.Tool.Apps.AppId.Parse("distill");
            var pennino = Atrium.Tool.Apps.AppId.Parse("pennino");
            service.RunAsync(distill, "distillsvc", "distill", envFolder + "/distill.env", keyFolder + "/distill-keys", CancellationToken.None).GetAwaiter().GetResult();
            service.RunAsync(pennino, "penninosvc", "pennino", envFolder + "/pennino.env", keyFolder + "/pennino-keys", CancellationToken.None).GetAwaiter().GetResult();
            Should.Throw<Atrium.Tool.Cli.AtriumToolException>(() =>
                service.RunAsync(pennino, "penninosvc", "pennino", envFolder + "/pennino.env", keyFolder + "/distill-keys/inner", CancellationToken.None).GetAwaiter().GetResult())
                .Message.ShouldContain("overlaps");

            _runner.Run("runuser", ["-u", "distillsvc", "--", "sh", "-c", "echo distill-secret > " + keyFolder + "/distill-keys/ring.key"], Wait);
            _runner.Run("runuser", ["-u", "penninosvc", "--", "sh", "-c", "echo pennino-secret > " + keyFolder + "/pennino-keys/ring.key"], Wait);
            Should.Throw<Atrium.Tool.Cli.AtriumToolException>(() => _runner.Run("runuser", ["-u", "penninosvc", "--", "cat", keyFolder + "/distill-keys/ring.key"], Wait))
                .Message.ShouldContain("Permission denied");
            Should.Throw<Atrium.Tool.Cli.AtriumToolException>(() => _runner.Run("runuser", ["-u", "distillsvc", "--", "ls", keyFolder + "/pennino-keys"], Wait))
                .Message.ShouldContain("Permission denied");

            var layout = LinuxAtriumLayout.Production();
            await Atrium.Tool.Platform.Linux.LinuxBackupComposition.Create(layout, _log.Factory, _log.Redactor).RunAsync(null, Atrium.Tool.Backup.BackupReasons.PreAppUpdate, CancellationToken.None);

            foreach (var app in new[] { distill, pennino })
            {
                var file = Directory.EnumerateFiles(layout.Backups(app), "*.atrbak").Single();
                var bytes = File.ReadAllBytes(file);
                bytes.AsSpan().IndexOf("distill-secret"u8).ShouldBe(-1);
                bytes.AsSpan().IndexOf("pennino-secret"u8).ShouldBe(-1);
            }

            UnregisterService().RunAsync(distill, false, CancellationToken.None).GetAwaiter().GetResult();
            Directory.Exists(keyFolder + "/pennino-keys").ShouldBeTrue();
            _runner.Run("runuser", ["-u", "penninosvc", "--", "cat", keyFolder + "/pennino-keys/ring.key"], Wait).Output.ShouldContain("pennino-secret");
        }
        finally
        {
            Directory.Delete(envFolder, true);
            Directory.Delete(keyFolder, true);
            foreach (var user in new[] { "distillsvc", "penninosvc" })
            {
                TryRun("userdel", user);
            }
        }
    }

    private LinuxUnregisterAppService UnregisterService()
    {
        var layout = LinuxAtriumLayout.Production();
        return new LinuxUnregisterAppService(
            new Atrium.Tool.Locking.LinuxProvisioningLock(layout.LockFile),
            new Atrium.Tool.Registry.RegistryStore(layout.Root, _log.For<Atrium.Tool.Registry.RegistryStore>()),
            port => new SocketPostgresAdmin(port),
            new LinuxClusterProvisioner(layout, _runner, _systemd, TimeProvider.System, _log.For<LinuxClusterProvisioner>()),
            new Atrium.Tool.Speech.SpeechClientFile(layout, new SpeechUnixAclWriter(_runner)),
            TimeProvider.System,
            _log.For<LinuxUnregisterAppService>(),
            (registry, id, token) => Atrium.Tool.Platform.Linux.LinuxBackupComposition.Create(layout, _log.Factory, _log.Redactor).RunWithRegistryAsync(registry, [id], Atrium.Tool.Backup.BackupReasons.PreDelete, token));
    }

    [Test]
    public async Task Speech_service_runs_as_its_own_user_and_refuses_requests_without_a_key()
    {
        var publish = Environment.GetEnvironmentVariable("ATRIUM_STT_PUBLISH");
        var version = Environment.GetEnvironmentVariable("ATRIUM_STT_VERSION");
        if (string.IsNullOrEmpty(publish) || string.IsNullOrEmpty(version))
        {
            Assert.Ignore("No Klacks.Stt publish folder was provided.");
        }

        var layout = LinuxAtriumLayout.Production();
        var sttFolder = Path.Combine(layout.ProgramBase, "stt");
        Directory.CreateDirectory(sttFolder);
        _runner.Run("cp", ["-a", publish + "/.", sttFolder], Wait);
        File.WriteAllText(Path.Combine(sttFolder, "stt-version.txt"), version);
        try
        {
            try
            {
                EnsureService().RunAsync(CancellationToken.None).GetAwaiter().GetResult();
            }
            catch (Atrium.Tool.Cli.AtriumToolException failure)
            {
                var unit = File.ReadAllText("/etc/systemd/system/atrium-speech.service");
                var verify = new System.Diagnostics.Process { StartInfo = new System.Diagnostics.ProcessStartInfo("journalctl", ["-u", "atrium-speech.service", "-n", "40", "--no-pager"]) { RedirectStandardError = true, RedirectStandardOutput = true } };
                verify.Start();
                var text = verify.StandardError.ReadToEnd() + verify.StandardOutput.ReadToEnd();
                throw new InvalidOperationException(failure.Message + "\n" + unit + "\n" + text, failure);
            }

            var registry = File.ReadAllText(layout.RegistryFile);
            registry.ShouldContain("\"stt\"");
            _runner.Run("systemctl", ["is-active", "atrium-speech.service"], Wait).Output.Trim().ShouldBe("active");
            _runner.Run("ps", ["-o", "user=", "-C", "Klacks.Stt"], Wait).Output.Trim().ShouldBe("atrium-speech");
            var port = System.Text.Json.Nodes.JsonNode.Parse(registry)!["stt"]!["port"]!.GetValue<int>();
            new LinuxPortOwner(_runner).Of(port).ShouldBe("AtriumSpeech");
            new LinuxPortOwner(_runner).Of(port + 1000).ShouldBeNull();
            using var client = new HttpClient();
            (await client.GetAsync($"http://127.0.0.1:{port}/version")).StatusCode.ShouldBe(System.Net.HttpStatusCode.Unauthorized);
            Should.Throw<Atrium.Tool.Cli.AtriumToolException>(() => _runner.Run("runuser", ["-u", "nobody", "--", "cat", Path.Combine(layout.Speech, "admin-token")], Wait))
                .Message.ShouldContain("Permission denied");

            var envFolder = "/etc/atrium-test-apps";
            Directory.CreateDirectory(envFolder);
            _runner.Run("useradd", ["--system", "--no-create-home", "--shell", "/usr/sbin/nologin", "distillsvc"], Wait);
            try
            {
                var distill = Atrium.Tool.Apps.AppId.Parse("distill");
                RegisterService().RunAsync(distill, "distillsvc", "distill", envFolder + "/distill.env", CancellationToken.None).GetAwaiter().GetResult();
                var env = File.ReadAllLines(envFolder + "/distill.env");
                var key = env.Single(line => line.StartsWith("Speech__ApiKey=", StringComparison.Ordinal))["Speech__ApiKey=".Length..];
                env.ShouldContain($"Speech__LocalSttUrl=http://127.0.0.1:{port}/");
                var hash = Atrium.Tool.Speech.SpeechClientFile.Hash(key);
                File.ReadAllText(Path.Combine(layout.Speech, "clients")).ShouldContain("distill " + hash);
                File.ReadAllText(Path.Combine(layout.Speech, "clients")).ShouldNotContain(key);
                File.GetUnixFileMode(Path.Combine(layout.Speech, "clients")).ShouldBe(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead);

                RegisterService().RunAsync(distill, "distillsvc", "distill", envFolder + "/distill.env", CancellationToken.None).GetAwaiter().GetResult();
                File.ReadAllLines(envFolder + "/distill.env").ShouldContain("Speech__ApiKey=" + key);

                var accepted = false;
                for (var attempt = 0; attempt < 10 && !accepted; attempt++)
                {
                    using var request = new HttpRequestMessage(HttpMethod.Get, $"http://127.0.0.1:{port}/version");
                    request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", key);
                    accepted = (await client.SendAsync(request)).StatusCode != System.Net.HttpStatusCode.Unauthorized;
                    if (!accepted)
                    {
                        await Task.Delay(TimeSpan.FromSeconds(1));
                    }
                }

                accepted.ShouldBeTrue();

                var modelOptions = new Atrium.Tool.Cli.ModelsOptions(true, distill, "parakeet-tdt-0.6b-v3-int8", true);
                LinuxModelsComposition.Run(modelOptions, _log.Redactor, TextWriter.Null).ShouldBe(0);
                File.ReadAllText(layout.RegistryFile).ShouldContain("parakeet-tdt-0.6b-v3-int8");
                LinuxModelsComposition.Run(modelOptions with { Add = false }, _log.Redactor, TextWriter.Null).ShouldBe(0);
                File.ReadAllText(layout.RegistryFile).ShouldNotContain("parakeet-tdt-0.6b-v3-int8");

                UnregisterService().RunAsync(distill, false, CancellationToken.None).GetAwaiter().GetResult();
                File.ReadAllText(Path.Combine(layout.Speech, "clients")).ShouldNotContain("distill ");
            }
            finally
            {
                Directory.Delete(envFolder, true);
                TryRun("userdel", "distillsvc");
            }
        }
        finally
        {
            TryRun("systemctl", "disable", "--now", "atrium-speech.service");
            File.Delete("/etc/systemd/system/atrium-speech.service");
            TryRun("systemctl", "daemon-reload");
            TryRun("userdel", "atrium-speech");
            Directory.Delete(layout.ProgramBase, true);
            foreach (var folder in new[] { layout.Speech, layout.SttModels })
            {
                if (Directory.Exists(folder))
                {
                    Directory.Delete(folder, true);
                }
            }
        }
    }

    [Test]
    public void Recovery_key_is_shown_once_confirmed_by_typing_the_last_group_and_status_turns_ok()
    {
        EnsureService().RunAsync(CancellationToken.None).GetAwaiter().GetResult();
        var options = new Atrium.Tool.Status.StatusOptions(false, true);
        using var statusLog = new Atrium.Tool.Logging.AtriumLog(new Atrium.Tool.Logging.SecretRedactor(), [], TimeProvider.System);
        Atrium.Tool.Platform.Linux.LinuxStatusComposition.Run(options, statusLog, new StringWriter()).ShouldBe((int)AtriumExitCode.RecoveryKeyMissing);
        var output = new StringWriter();

        using (var host = LinuxHost.Open("test", _log.Redactor, TextWriter.Null))
        {
            LinuxRecoveryKeyComposition.Run(host, new LastGroupReader(output), output).ShouldBe(0);
        }

        var key = output.ToString().Split('\n').Select(line => line.Trim()).Single(line => line.Count(character => character == '-') >= 10);
        var registry = File.ReadAllText(LinuxAtriumLayout.Production().RegistryFile);
        registry.ShouldNotContain(key);
        registry.ShouldContain("confirmed");
        Atrium.Tool.Platform.Linux.LinuxStatusComposition.Run(options, statusLog, new StringWriter()).ShouldBe(0);
    }

    [Test]
    public void Remove_refuses_while_an_app_is_registered_keeps_data_by_default_and_never_touches_the_distribution_cluster()
    {
        var envFolder = "/etc/atrium-test-apps";
        Directory.CreateDirectory(envFolder);
        _runner.Run("useradd", ["--system", "--no-create-home", "--shell", "/usr/sbin/nologin", "distillsvc"], Wait);
        try
        {
            EnsureService().RunAsync(CancellationToken.None).GetAwaiter().GetResult();
            var distill = Atrium.Tool.Apps.AppId.Parse("distill");
            RegisterService().RunAsync(distill, "distillsvc", "distill", envFolder + "/distill.env", CancellationToken.None).GetAwaiter().GetResult();
            using var host = LinuxHost.Open("test", _log.Redactor, TextWriter.Null);
            var remove = LinuxRemoveComposition.Create(host, TextWriter.Null);

            Should.Throw<Atrium.Tool.Cli.AtriumToolException>(() => remove.Run(false)).Code.ShouldBe(AtriumExitCode.AppsRegistered);

            UnregisterService().RunAsync(distill, true, CancellationToken.None).GetAwaiter().GetResult();
            remove.Run(false);
            Atrium.Tool.Registry.RegistryJson.Parse(File.ReadAllText(LinuxAtriumLayout.Production().RegistryFile)).Removed.ShouldBeTrue();
            _systemd.UnitExists(AtriumNames.PostgresUnitName).ShouldBeFalse();
            _runner.Run("pg_lsclusters", ["--no-header"], Wait).Output.ShouldContain("atrium");

            EnsureService().RunAsync(CancellationToken.None).GetAwaiter().GetResult();
            remove.Run(true);
            Directory.Exists(LinuxAtriumLayout.Production().Root).ShouldBeFalse();
            var clusters = _runner.Run("pg_lsclusters", ["--no-header"], Wait).Output;
            clusters.ShouldNotContain("atrium");
            clusters.ShouldContain("main");
        }
        finally
        {
            Directory.Delete(envFolder, true);
            TryRun("userdel", "distillsvc");
        }
    }

    [Test]
    public async Task An_app_can_be_registered_with_another_database_name_and_that_name_cannot_change()
    {
        var envFolder = "/etc/atrium-test-apps";
        Directory.CreateDirectory(envFolder);
        _runner.Run("useradd", ["--system", "--no-create-home", "--shell", "/usr/sbin/nologin", "distillsvc"], Wait);
        try
        {
            EnsureService().RunAsync(CancellationToken.None).GetAwaiter().GetResult();
            var app = Atrium.Tool.Apps.AppId.Parse("distill");
            var copy = Atrium.Tool.Apps.DatabaseName.Parse("distill_copy");

            await RegisterService().RunAsync(
                new LinuxRegisterAppRequest(app, "distillsvc", "distill", envFolder + "/distill.env", Database: copy), CancellationToken.None);

            File.ReadAllText(envFolder + "/distill.env").ShouldContain("Database=distill_copy;");
            Psql("distillsvc", "distill", "distill_copy", "select 1").ShouldBe("1");
            var refused = await Should.ThrowAsync<Atrium.Tool.Cli.AtriumToolException>(() => RegisterService().RunAsync(
                new LinuxRegisterAppRequest(app, "distillsvc", "distill", envFolder + "/distill.env"), CancellationToken.None));
            refused.Message.ShouldContain("cannot change");
            await UnregisterService().RunAsync(app, true, CancellationToken.None);
            _runner.Run("runuser", ["-u", "postgres", "--", "psql", "-p", "5580", "-At", "-c", "select count(*) from pg_database where datname = 'distill_copy'"], Wait).Output.Trim().ShouldBe("0");
        }
        finally
        {
            Directory.Delete(envFolder, true);
            TryRun("userdel", "distillsvc");
        }
    }

    private sealed class LastGroupReader(StringWriter shown) : TextReader
    {
        public override string? ReadLine()
        {
            var key = shown.ToString().Split('\n').Select(line => line.Trim()).First(line => line.Count(character => character == '-') >= 10);
            return key[(key.LastIndexOf('-') + 1)..];
        }
    }

    private void Sql(string osUser, string sql) => Psql(osUser, "distill", "distill", sql);

    private string Psql(string osUser, string role, string database, string sql) =>
        _runner.Run("runuser", ["-u", osUser, "--", "psql", "-h", Socket, "-p", "5580", "-U", role, "-d", database, "-At", "-c", sql], Wait).Output.Trim();

    private string Psql(string osUser, string role, string database)
    {
        var result = _runner.Run("runuser", ["-u", osUser, "--", "psql", "-h", Socket, "-p", "5580", "-U", role, "-d", database, "-At", "-c", "select 1"], Wait);
        return result.Output.Trim();
    }

    private LinuxRegisterAppService RegisterService() => new(
        new Atrium.Tool.Locking.LinuxProvisioningLock(LinuxAtriumLayout.Production().LockFile),
        new Atrium.Tool.Registry.RegistryStore(LinuxAtriumLayout.Production().Root, _log.For<Atrium.Tool.Registry.RegistryStore>()),
        LinuxAtriumLayout.Production(),
        port => new SocketPostgresAdmin(port),
        new LinuxClusterProvisioner(LinuxAtriumLayout.Production(), _runner, _systemd, TimeProvider.System, _log.For<LinuxClusterProvisioner>()),
        _runner,
        _log.Redactor,
        TimeProvider.System,
        _log.For<LinuxRegisterAppService>());

    private LinuxEnsureService EnsureService() => new(
        LinuxAtriumLayout.Production(),
        "0.1.0",
        new LinuxClusterProvisioner(LinuxAtriumLayout.Production(), _runner, _systemd, TimeProvider.System, _log.For<LinuxClusterProvisioner>()),
        _systemd,
        port => new SocketPostgresAdmin(port),
        new Atrium.Tool.Locking.LinuxProvisioningLock(LinuxAtriumLayout.Production().LockFile),
        new Atrium.Tool.Registry.RegistryStore(LinuxAtriumLayout.Production().Root, _log.For<Atrium.Tool.Registry.RegistryStore>()),
        new Atrium.Tool.Ports.TcpPortProbe(),
        "/usr/lib/atrium/atrium",
        _log.For<LinuxEnsureService>(),
        new LinuxSpeechProvisioner(
            LinuxAtriumLayout.Production(), _systemd, _runner, new Atrium.Tool.Ports.TcpPortProbe(), new Atrium.Tool.Speech.HttpSpeechProbe(), _log.Redactor, _log.For<LinuxSpeechProvisioner>(), TimeSpan.FromSeconds(60)));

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

// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Diagnostics;
using System.Runtime.Versioning;
using System.Text.Json.Nodes;
using Atrium.Backup.Format.Archive;
using Atrium.Backup.Format.Header;
using Atrium.Backup.Format.Wraps;
using Atrium.Tool.Apps;
using Atrium.Tool.Constants;
using Atrium.Tool.Logging;
using Atrium.Tool.Paths;
using Atrium.Tool.Registry;
using Atrium.Tool.Platform.Windows;
using Atrium.Tool.Postgres;
using Atrium.Tool.Secrets;
using Atrium.Tool.Tests.Support;
using Npgsql;
using Shouldly;

namespace Atrium.Tool.Tests.Ensure;

[TestFixture]
[Category(ElevatedTestGate.Category)]
[SupportedOSPlatform("windows")]
[NonParallelizable]
public class ProvisioningElevatedTests
{
    private const string PayloadVariable = "ATRIUM_IT_PAYLOAD";
    private const string ServicesKey = @"SYSTEM\CurrentControlSet\Services\";
    private const string ArpKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Atrium";
    private static readonly string[] FakeForeignServices = ["KlacksPostgres", "KlacksStt", "CogiArtAuditusPostgres"];

    private string _payload = null!;
    private string _root = null!;
    private readonly Dictionary<string, string> _foreignBefore = [];
    private AppCredentials? _appA;
    private AppCredentials? _appB;
    private string? _recoveryKey;

    [OneTimeSetUp]
    public void OneTimeSetUp()
    {
        if (!OperatingSystem.IsWindows())
        {
            Assert.Ignore("Windows ensure.");
        }

        ElevatedTestGate.Require();
        _payload = Environment.GetEnvironmentVariable(PayloadVariable) ?? throw new InvalidOperationException("ATRIUM_IT_PAYLOAD is missing.");
        Directory.CreateDirectory(ElevatedTestGate.Root);
        _root = Path.Combine(ElevatedTestGate.Root, "ensure");
        foreach (var name in FakeForeignServices)
        {
            Sc("create", name, "binPath=", @"C:\Windows\System32\cmd.exe /c exit 0", "start=", "demand", "DisplayName=", name + " fake").ShouldBe(0);
            _foreignBefore[name] = ServiceSnapshot(name);
        }
    }

    [OneTimeTearDown]
    public void OneTimeTearDown()
    {
        if (!OperatingSystem.IsWindows() || _root is null)
        {
            return;
        }

        foreach (var name in FakeForeignServices)
        {
            Sc("delete", name);
        }
    }

    [Test]
    [Order(1)]
    public void Auditus_setup_beside_the_old_structure_exits_6_and_changes_nothing()
    {
        var (code, _) = Atrium("ensure", "--payload", _payload, "--app-hint", "auditus", "--language", "de");

        code.ShouldBe((int)AtriumExitCode.LegacyAuditus);
        File.Exists(Path.Combine(_root, AtriumNames.RegistryFile)).ShouldBeFalse();
        ServiceSnapshot(AtriumNames.PostgresService).ShouldBeEmpty();
    }

    [Test]
    [Order(2)]
    public async Task Ensure_installs_postgres_that_answers_select_1()
    {
        var (code, output) = Atrium("ensure", "--payload", _payload, "--app-hint", "auditus", "--allow-legacy-auditus", "--language", "de");

        code.ShouldBe(0, output);
        output.ShouldContain("installed Atrium");
        var registry = JsonNode.Parse(File.ReadAllText(Path.Combine(_root, AtriumNames.RegistryFile)))!;
        Schema.SchemaFiles.Evaluate(Schema.SchemaFiles.Registry, registry).IsValid.ShouldBeTrue();
        var port = registry["postgres"]!["port"]!.GetValue<int>();
        port.ShouldBeInRange(AtriumDefaults.PostgresFirstPort, AtriumDefaults.PostgresFirstPort + AtriumDefaults.PostgresPortSearchWidth - 1);
        (await Admin(port).ScalarAsync("SELECT 1", CancellationToken.None)).ShouldBe(1);
        (await Admin(port).ScalarAsync("SELECT rolbypassrls FROM pg_roles WHERE rolname = 'atrium_backup'", CancellationToken.None)).ShouldBe(true);
        ServiceValue(AtriumNames.PostgresService, "DisplayName").ShouldBe("Atrium Datenbank");
        ServiceValue(AtriumNames.PostgresService, "ObjectName").ShouldBe(@"NT AUTHORITY\NetworkService");
        using var arp = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(ArpKey)!;
        arp.GetValue("NoModify").ShouldBe(1);
        arp.GetValue("NoRepair").ShouldBe(1);
        arp.GetValue("DisplayName").ShouldBe("Atrium");
        ForeignServicesUnchanged();
        ClusterFilesBelongToAdministrators();
        await SpeechRunsLockedDown(registry);
    }

    private static async Task ClientKeyReadsButCannotInstall(string secrets)
    {
        var url = new Uri(File.ReadAllText(Path.Combine(secrets, SecretNames.SpeechLocalSttUrl)));
        var key = File.ReadAllText(Path.Combine(secrets, SecretNames.SpeechApiKey));
        (await new Atrium.Tool.Speech.HttpSpeechProbe().VersionAsync(url, key, CancellationToken.None)).ShouldBe("1.3.0");
        using var client = new HttpClient(new SocketsHttpHandler { UseProxy = false });
        using var install = new HttpRequestMessage(HttpMethod.Post, new Uri(url, "v1/models/" + AtriumNames.ParakeetModel));
        install.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", key);
        using var refused = await client.SendAsync(install);
        refused.StatusCode.ShouldBe(System.Net.HttpStatusCode.Unauthorized);
    }

    private async Task SpeechRunsLockedDown(JsonNode registry)
    {
        var url = new Uri(registry["stt"]!["url"]!.GetValue<string>());
        registry["stt"]!["port"]!.GetValue<int>().ShouldBeInRange(AtriumDefaults.SpeechFirstPort, AtriumDefaults.SpeechFirstPort + AtriumDefaults.SpeechPortSearchWidth - 1);
        ServiceValue(AtriumNames.SpeechService, "ObjectName").ShouldBe(@"NT SERVICE\AtriumSpeech");
        var probe = new Atrium.Tool.Speech.HttpSpeechProbe();
        (await probe.StatusAsync(new Uri(url, "health"), null, CancellationToken.None)).ShouldBe(System.Net.HttpStatusCode.OK);
        (await probe.StatusAsync(new Uri(url, "version"), null, CancellationToken.None)).ShouldBe(System.Net.HttpStatusCode.Unauthorized);
        var tokenFile = Path.Combine(_root, AtriumPaths.SpeechFolder, AtriumPaths.SpeechAdminTokenFile);
        var token = File.ReadAllText(tokenFile);
        (await probe.VersionAsync(url, token, CancellationToken.None)).ShouldBe(registry["stt"]!["version"]!.GetValue<string>());
        var environment = (string[])ServiceValue(AtriumNames.SpeechService, "Environment")!;
        environment.ShouldContain("Stt__ApiKeyFile=" + tokenFile);
        environment.ShouldAllBe(line => !line.Contains(token));
        var broad = new[] { WellKnownSids.Users, WellKnownSids.AuthenticatedUsers, "S-1-1-0" };
        new FileInfo(tokenFile).GetAccessControl()
            .GetAccessRules(true, true, typeof(System.Security.Principal.SecurityIdentifier))
            .Cast<System.Security.AccessControl.FileSystemAccessRule>()
            .ShouldAllBe(rule => !broad.Contains(rule.IdentityReference.Value));
    }

    [Test]
    [Order(6)]
    public void Older_payload_changes_nothing()
    {
        var older = Path.Combine(ElevatedTestGate.Root, "payload-older");
        CopyFolder(_payload, older);
        var manifestPath = Path.Combine(older, "payload.json");
        var manifest = JsonNode.Parse(File.ReadAllText(manifestPath))!;
        manifest["atriumVersion"] = "0.0.1";
        File.WriteAllText(manifestPath, manifest.ToJsonString());
        var registryBefore = File.ReadAllText(Path.Combine(_root, AtriumNames.RegistryFile));

        var (code, output) = Atrium("ensure", "--payload", older);

        code.ShouldBe(0, output);
        output.ShouldContain("kept newer Atrium");
        File.ReadAllText(Path.Combine(_root, AtriumNames.RegistryFile)).ShouldBe(registryBefore);
        Directory.Exists(Path.Combine(_root + "-program", "versions", "0.0.1")).ShouldBeFalse();
    }

    [Test]
    [Order(7)]
    public void Two_processes_run_one_after_the_other()
    {
        var folder = Path.Combine(ElevatedTestGate.Root, "lock-probe");
        Directory.CreateDirectory(folder);
        var records = new[] { Path.Combine(folder, "a.txt"), Path.Combine(folder, "b.txt") };
        var processes = records.Select(record => StartAtrium("dev-lock-probe", "--hold-ms", "1500", "--record", record)).ToList();
        foreach (var process in processes)
        {
            process.WaitForExit(TimeSpan.FromMinutes(2)).ShouldBeTrue();
            process.ExitCode.ShouldBe(0, process.StandardError.ReadToEnd());
            process.Dispose();
        }

        var intervals = records.Select(record =>
        {
            var lines = File.ReadAllLines(record);
            return (Start: long.Parse(lines[0]["start ".Length..], System.Globalization.CultureInfo.InvariantCulture),
                End: long.Parse(lines[1]["end ".Length..], System.Globalization.CultureInfo.InvariantCulture));
        }).OrderBy(interval => interval.Start).ToList();
        TestContext.Out.WriteLine($"lock intervals: {intervals[0]} {intervals[1]}");
        intervals[1].Start.ShouldBeGreaterThanOrEqualTo(intervals[0].End);
    }

    [Test]
    [Order(8)]
    public async Task Rebuilt_payload_of_the_same_version_replaces_the_program_files_and_postgres_runs()
    {
        var rebuilt = Path.Combine(ElevatedTestGate.Root, "payload-rebuilt");
        CopyFolder(_payload, rebuilt);
        const string changed = "pgsql/share/postgresql.conf.sample";
        var changedPath = Path.Combine(rebuilt, changed.Replace('/', Path.DirectorySeparatorChar));
        File.AppendAllText(changedPath, "\n# rebuilt\n");
        var manifestPath = Path.Combine(rebuilt, "payload.json");
        var manifest = JsonNode.Parse(File.ReadAllText(manifestPath))!;
        manifest["files"]!.AsArray().Single(file => file!["path"]!.GetValue<string>() == changed)!["sha256"] =
            Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(changedPath)));
        File.WriteAllText(manifestPath, manifest.ToJsonString());
        var versionsRoot = Path.Combine(_root + "-program", "versions");
        var installed = Path.Combine(versionsRoot, manifest["atriumVersion"]!.GetValue<string>(), changed.Replace('/', Path.DirectorySeparatorChar));

        var (code, output) = Atrium("ensure", "--payload", rebuilt);

        code.ShouldBe(0, output);
        output.ShouldContain("repaired Atrium");
        File.ReadAllText(installed).ShouldEndWith("# rebuilt\n");
        Directory.GetDirectories(versionsRoot).Select(Path.GetFileName).ShouldAllBe(name => !name!.StartsWith('.'));
        var registry = JsonNode.Parse(File.ReadAllText(Path.Combine(_root, AtriumNames.RegistryFile)))!;
        (await Admin(registry["postgres"]!["port"]!.GetValue<int>()).ScalarAsync("SELECT 1", CancellationToken.None)).ShouldBe(1);
        ForeignServicesUnchanged();
    }

    [Test]
    [Order(9)]
    public async Task Apps_are_isolated_and_their_roles_are_restricted()
    {
        var (port, admin) = ClusterAdmin();
        var provisioner = new AppProvisioner(admin, new SecretRedactor());
        _appA = await provisioner.EnsureAsync(AppId.Parse("ita"), DatabaseName.Parse("ita"), newPassword: false, CancellationToken.None);
        _appB = await provisioner.EnsureAsync(AppId.Parse("itb"), DatabaseName.Parse("itb"), newPassword: false, CancellationToken.None);
        await provisioner.ApplyAccessAsync(DataDir(), [new AppDatabase(_appA.Database, _appA.Role), new AppDatabase(_appB.Database, _appB.Role)], CancellationToken.None);

        (await AppScalar(port, _appA, "ita", "SELECT current_user")).ShouldBe("ita");
        var crossed = await Should.ThrowAsync<PostgresException>(() => AppScalar(port, _appA, "itb", "SELECT 1"));
        TestContext.Out.WriteLine($"ita on itb: {crossed.SqlState} {crossed.MessageText}");
        crossed.SqlState.ShouldBeOneOf(PostgresErrorCodes.InvalidAuthorizationSpecification, PostgresErrorCodes.InsufficientPrivilege);
        (await admin.ScalarAsync("SELECT has_database_privilege('public', 'itb', 'CONNECT')", CancellationToken.None)).ShouldBe(false);
        (await admin.ScalarAsync(
            "SELECT bool_or(rolsuper OR rolcreatedb OR rolcreaterole OR rolreplication OR rolbypassrls) FROM pg_roles WHERE rolname IN ('ita', 'itb')",
            CancellationToken.None)).ShouldBe(false);
        (await admin.ScalarAsync(
            "SELECT count(*) FROM pg_hba_file_rules WHERE error IS NOT NULL OR 'all' = ANY(database) OR 'all' = ANY(user_name)",
            CancellationToken.None)).ShouldBe(0L);
        (await admin.ScalarAsync("SELECT 1", CancellationToken.None)).ShouldBe(1);
    }

    [Test]
    [Order(10)]
    public async Task App_role_runs_an_ef_style_migration()
    {
        var (port, _) = ClusterAdmin();
        await using var connection = new NpgsqlConnection(AppConnectionString(port, _appA!, "ita"));
        await connection.OpenAsync();
        foreach (var sql in new[]
        {
            "CREATE TABLE \"__EFMigrationsHistory\" (\"MigrationId\" character varying(150) NOT NULL PRIMARY KEY, \"ProductVersion\" character varying(32) NOT NULL)",
            "CREATE TABLE orders (id bigint GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY, title text NOT NULL)",
            "ALTER TABLE orders ADD COLUMN note text",
            "CREATE INDEX ix_orders_title ON orders (title)",
            "INSERT INTO orders (title) VALUES ('first')",
            "UPDATE orders SET note = 'migrated' WHERE title = 'first'",
            "INSERT INTO \"__EFMigrationsHistory\" VALUES ('20261219000000_Initial', '10.0.0')",
        })
        {
            await using var command = new NpgsqlCommand(sql, connection);
            await command.ExecuteNonQueryAsync();
        }

        await using var check = new NpgsqlCommand("SELECT note FROM orders WHERE title = 'first'", connection);
        (await check.ExecuteScalarAsync()).ShouldBe("migrated");
    }

    [Test]
    [Order(11)]
    public async Task Second_provisioning_keeps_the_password_unless_a_new_one_is_asked_for()
    {
        var (port, admin) = ClusterAdmin();
        var provisioner = new AppProvisioner(admin, new SecretRedactor());

        var kept = await provisioner.EnsureAsync(AppId.Parse("ita"), DatabaseName.Parse("ita"), newPassword: false, CancellationToken.None);

        kept.NewPassword.ShouldBeNull();
        (await AppScalar(port, _appA!, "ita", "SELECT 1")).ShouldBe(1);

        var rotated = await provisioner.EnsureAsync(AppId.Parse("ita"), DatabaseName.Parse("ita"), newPassword: true, CancellationToken.None);

        (await AppScalar(port, rotated, "ita", "SELECT 1")).ShouldBe(1);
        var old = await Should.ThrowAsync<PostgresException>(() => AppScalar(port, _appA!, "ita", "SELECT 1"));
        old.SqlState.ShouldBe(PostgresErrorCodes.InvalidPassword);
    }

    [Test]
    [Order(12)]
    public void App_backup_folders_let_the_service_account_read_its_backups_and_write_only_app_made()
    {
        var layout = new WindowsAtriumLayout(_root, _root + "-program");
        var service = new System.Security.Principal.SecurityIdentifier(WellKnownSids.LocalService);

        AppBackupFolders.Ensure(layout, AppId.Parse("ita"), service.Value, new WindowsAclWriter());

        var appFolder = layout.Backups(AppId.Parse("ita"));
        RightsOf(appFolder, service).ShouldBe(System.Security.AccessControl.FileSystemRights.ReadAndExecute);
        RightsOf(Path.Combine(appFolder, "app-made"), service).HasFlag(System.Security.AccessControl.FileSystemRights.Modify).ShouldBeTrue();
        foreach (var folder in new[] { appFolder, Path.Combine(appFolder, "app-made") })
        {
            RightsOf(folder, new System.Security.Principal.SecurityIdentifier(WellKnownSids.Users)).ShouldBe(default);
            RightsOf(folder, new System.Security.Principal.SecurityIdentifier(WellKnownSids.AuthenticatedUsers)).ShouldBe(default);
        }
    }

    [Test]
    [Order(13)]
    public void Secrets_readable_by_service_sid_only()
    {
        var layout = new WindowsAtriumLayout(_root, _root + "-program");
        var parent = Directory.CreateDirectory(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "AtriumIT-" + Guid.NewGuid().ToString("N"))).FullName;
        var target = Path.Combine(parent, "ita-secrets");
        var service = new System.Security.Principal.SecurityIdentifier(WellKnownSids.LocalService);
        var writer = new WindowsKeyPerFileSecretsWriter(layout, new WindowsAclWriter());
        var values = new Dictionary<string, string> { [SecretNames.BackupKey] = "a2V5", [SecretNames.RegistryPath] = @"C:\x\atrium.json" };

        writer.Validate(target, AppId.Parse("ita"), []);
        writer.Write(target, service.Value, values);
        writer.Validate(target, AppId.Parse("ita"), []);

        var entries = new[] { target }.Concat(Directory.GetFiles(target)).ToList();
        entries.Count.ShouldBe(3);
        foreach (var entry in entries)
        {
            FileSystemSecurityOf(entry).GetOwner(typeof(System.Security.Principal.SecurityIdentifier))!.Value.ShouldBe(WellKnownSids.Administrators);
            FileSystemSecurityOf(entry).AreAccessRulesProtected.ShouldBeTrue();
            RightsOf(entry, service).ShouldBe(System.Security.AccessControl.FileSystemRights.ReadAndExecute);
            RightsOf(entry, new System.Security.Principal.SecurityIdentifier(WellKnownSids.Users)).ShouldBe(default);
            RightsOf(entry, new System.Security.Principal.SecurityIdentifier(WellKnownSids.AuthenticatedUsers)).ShouldBe(default);
        }

        Directory.Delete(parent, true);
    }

    [Test]
    [Order(14)]
    public async Task Concurrent_register_both_succeed_registry_valid()
    {
        var parent = Directory.CreateDirectory(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "AtriumIT-" + Guid.NewGuid().ToString("N"))).FullName;
        var apps = new[] { "rpa", "rpb" };
        var processes = apps.Select(app => StartAtrium(
            "register-app", "--app", app, "--service-account", @"NT SERVICE\AtriumPostgres", "--service-name", "AtriumPostgres",
            "--secrets-out", Path.Combine(parent, app), "--app-version", "1.0.0")).ToList();
        foreach (var process in processes)
        {
            var stderr = process.StandardError.ReadToEndAsync();
            process.WaitForExit(TimeSpan.FromMinutes(5)).ShouldBeTrue();
            TestContext.Out.WriteLine(await stderr);
            process.ExitCode.ShouldBe(0);
            process.Dispose();
        }

        var registry = RegistryJson.Parse(File.ReadAllText(Path.Combine(_root, AtriumNames.RegistryFile)));
        registry.Apps.Select(entry => entry.Id).ShouldBe(apps, ignoreOrder: true);
        foreach (var app in apps)
        {
            var connection = File.ReadAllText(Path.Combine(parent, app, SecretNames.ConnectionString));
            await using var data = Npgsql.NpgsqlDataSource.Create(connection);
            await using var command = data.CreateCommand("SELECT current_user");
            (await command.ExecuteScalarAsync()).ShouldBe(app);
            File.Exists(Path.Combine(parent, app, SecretNames.BackupKey)).ShouldBeTrue();
            await ClientKeyReadsButCannotInstall(Path.Combine(parent, app));
        }

        ServiceAccountSid.VirtualServiceSid("AtriumPostgres")
            .ShouldBe(new System.Security.Principal.NTAccount(@"NT SERVICE\AtriumPostgres").Translate(typeof(System.Security.Principal.SecurityIdentifier)).Value);
        var second = Atrium("register-app", "--app", "rpa", "--service-account", @"NT SERVICE\AtriumPostgres", "--service-name", "AtriumPostgres",
            "--secrets-out", Path.Combine(parent, "rpa"));
        second.Code.ShouldBe(0, second.Output);
        RegistryJson.Parse(File.ReadAllText(Path.Combine(_root, AtriumNames.RegistryFile))).Apps.Count.ShouldBe(2);
        await ModelNeedsInstallAndRemove(parent);
        await BackupWithRlsLargeObjectAndConcurrentWrites(parent);
        Directory.Delete(parent, true);
    }

    private void SecondTargetCopiesFinishedBackups()
    {
        var second = Path.Combine(_root, "second-target");
        var refused = Atrium("backup-target", "--set", "relative-folder");
        refused.Code.ShouldNotBe(0);
        Atrium("backup-target", "--set", second).Code.ShouldBe(0);

        var run = Atrium("backup", "--app", "rpa", "--reason", "pre-app-update");

        run.Code.ShouldBe(0, run.Output);
        Directory.EnumerateFiles(Path.Combine(second, "rpa"), "*.atrbak").ShouldNotBeEmpty();
        var status = Atrium("status", "--json");
        JsonNode.Parse(status.Output)!["secondTarget"]!["stale"]!.GetValue<bool>().ShouldBeFalse();
        Atrium("backup-target", "--clear").Code.ShouldBe(0);
        JsonNode.Parse(Atrium("status", "--json").Output)!["secondTarget"]!["configured"]!.GetValue<bool>().ShouldBeFalse();
    }

    private async Task RestoreWithRecoveryKeyOnly(string file, string connectionString)
    {
        var keys = Path.Combine(_root, AtriumPaths.AdminFolder, AtriumPaths.MachineKeysFolder);
        var aside = keys + ".aside";
        Directory.Move(keys, aside);
        try
        {
            var refused = Atrium("restore", "--app", "rpa", "--backup", file);
            refused.Code.ShouldBe((int)AtriumExitCode.RecoveryKeyMismatch, refused.Output);
            await using (var data = NpgsqlDataSource.Create(connectionString))
            {
                await using var marker = data.CreateCommand("INSERT INTO busy (payload) VALUES ('before-recovery-restore')");
                await marker.ExecuteNonQueryAsync();
            }

            using var process = StartAtrium(["restore", "--app", "rpa", "--backup", file, "--recovery-key-prompt"], redirectInput: true);
            process.StandardInput.WriteLine(_recoveryKey);
            process.StandardInput.Close();
            var output = await process.StandardOutput.ReadToEndAsync() + await process.StandardError.ReadToEndAsync();
            process.WaitForExit(TimeSpan.FromMinutes(5)).ShouldBeTrue();
            process.ExitCode.ShouldBe(0, output);
            await using var back = NpgsqlDataSource.Create(connectionString);
            await using var gone = back.CreateCommand("SELECT count(*) FROM busy WHERE payload = 'before-recovery-restore'");
            (await gone.ExecuteScalarAsync()).ShouldBe(0L);
        }
        finally
        {
            Directory.Move(aside, keys);
        }
    }

    private async Task BackupWithRlsLargeObjectAndConcurrentWrites(string parent)
    {
        var connectionString = File.ReadAllText(Path.Combine(parent, "rpa", SecretNames.ConnectionString));
        await using (var data = NpgsqlDataSource.Create(connectionString))
        {
            foreach (var sql in new[]
            {
                "CREATE TABLE secured (id bigint GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY, owner_name text NOT NULL)",
                "ALTER TABLE secured ENABLE ROW LEVEL SECURITY",
                "ALTER TABLE secured FORCE ROW LEVEL SECURITY",
                "CREATE POLICY only_mine ON secured USING (owner_name = current_user) WITH CHECK (true)",
                "INSERT INTO secured (owner_name) VALUES ('rpa'), ('rpa'), ('nobody')",
                "CREATE TABLE busy (id bigint GENERATED BY DEFAULT AS IDENTITY PRIMARY KEY, payload text NOT NULL)",
                "INSERT INTO busy (payload) SELECT repeat('x', 200) FROM generate_series(1, 20000)",
                "SELECT lo_from_bytea(0, '\\x0102'::bytea)",
            })
            {
                await using var command = data.CreateCommand(sql);
                await command.ExecuteNonQueryAsync();
            }

            using var stop = new CancellationTokenSource();
            var inserts = 0;
            var firstInsert = new TaskCompletionSource();
            var writer = Task.Run(async () =>
            {
                while (!stop.IsCancellationRequested)
                {
                    await using var command = data.CreateCommand("INSERT INTO busy (payload) VALUES ('late')");
                    await command.ExecuteNonQueryAsync();
                    inserts++;
                    firstInsert.TrySetResult();
                }
            });
            await firstInsert.Task;
            var backup = Atrium("backup", "--app", "rpa", "--reason", "pre-app-update");
            await stop.CancelAsync();
            await writer;
            backup.Code.ShouldBe(0, backup.Output);
            inserts.ShouldBeGreaterThan(0);
            await using var live = data.CreateCommand("SELECT count(*) FROM busy");
            ((long)(await live.ExecuteScalarAsync())!).ShouldBeGreaterThan(20000L);
        }

        var folder = Path.Combine(_root, AtriumPaths.BackupsFolder, "rpa");
        var file = Directory.EnumerateFiles(folder, "*-pre-app-update.atrbak").Single();
        var appKey = Convert.FromBase64String(File.ReadAllText(Path.Combine(parent, "rpa", SecretNames.BackupKey)).Trim());
        using var reader = AtrbakFileReader.Open(File.OpenRead(file));
        var key = DataKeyWrap.Unwrap(reader.Header.DataKey.Wraps.Single(wrap => wrap.Kind == WrapKinds.App), appKey);
        var dumpFile = Path.Combine(parent, "rpa.dump");
        await using (var dump = File.Create(dumpFile))
        {
            reader.ExtractSection(0, key, dump);
        }

        using var counts = new MemoryStream();
        reader.ExtractSection(1, key, counts);
        var parsed = JsonNode.Parse(counts.ToArray())!;
        parsed["largeObjects"]!.GetValue<long>().ShouldBe(1);
        parsed["rows"]!["public.secured"]!.GetValue<long>().ShouldBe(3);
        var busyRows = parsed["rows"]!["public.busy"]!.GetValue<long>();
        busyRows.ShouldBeGreaterThanOrEqualTo(20000);

        var registry = RegistryJson.Parse(File.ReadAllText(Path.Combine(_root, AtriumNames.RegistryFile)));
        var target = new NpgsqlConnectionStringBuilder(File.ReadAllText(Path.Combine(parent, "rpb", SecretNames.ConnectionString)));
        using var restore = Process.Start(new ProcessStartInfo(Path.Combine(registry.Postgres.BinDir!, "pg_restore.exe"))
        {
            UseShellExecute = false,
            RedirectStandardError = true,
            ArgumentList = { "--no-owner", "--no-privileges", "--exit-on-error", $"--host={target.Host}", $"--port={target.Port}", $"--username={target.Username}", $"--dbname={target.Database}", dumpFile },
            Environment = { ["PGPASSWORD"] = target.Password },
        })!;
        var restoreError = await restore.StandardError.ReadToEndAsync();
        restore.WaitForExit();
        restore.ExitCode.ShouldBe(0, restoreError);
        await using var verify = NpgsqlDataSource.Create(target.ConnectionString);
        await using var restoredBusy = verify.CreateCommand("SELECT count(*) FROM busy");
        (await restoredBusy.ExecuteScalarAsync()).ShouldBe(busyRows);
        await using (var open = verify.CreateCommand("ALTER TABLE secured NO FORCE ROW LEVEL SECURITY; ALTER TABLE secured DISABLE ROW LEVEL SECURITY"))
        {
            await open.ExecuteNonQueryAsync();
        }

        await using var restoredSecured = verify.CreateCommand("SELECT count(*) FROM ONLY secured");
        (await restoredSecured.ExecuteScalarAsync()).ShouldBe(3L);
        await using var restoredLo = verify.CreateCommand("SELECT count(*) FROM pg_largeobject_metadata");
        (await restoredLo.ExecuteScalarAsync()).ShouldBe(1L);
        File.Delete(dumpFile);

        await using (var after = NpgsqlDataSource.Create(connectionString))
        {
            await using var marker = after.CreateCommand("INSERT INTO busy (payload) VALUES ('after-backup')");
            await marker.ExecuteNonQueryAsync();
        }

        var restored = Atrium("restore", "--app", "rpa", "--backup", file);
        restored.Code.ShouldBe(0, restored.Output);
        await using (var back = NpgsqlDataSource.Create(connectionString))
        {
            await using var gone = back.CreateCommand("SELECT count(*) FROM busy WHERE payload = 'after-backup'");
            (await gone.ExecuteScalarAsync()).ShouldBe(0L);
            await using var total = back.CreateCommand("SELECT count(*) FROM busy");
            (await total.ExecuteScalarAsync()).ShouldBe(busyRows);
        }

        var cluster = Admin(registry.Postgres.Port);
        (await cluster.ScalarAsync("SELECT count(*) FROM pg_database WHERE datname LIKE 'rpa\\_prerestore\\_%'", CancellationToken.None)).ShouldBe(1L);
        (await cluster.ScalarAsync("SELECT count(*) FROM pg_database WHERE datname = 'rpa_restore'", CancellationToken.None)).ShouldBe(0L);
        (await cluster.ScalarAsync($"SELECT count(*) FROM pg_roles WHERE rolname = '{AtriumNames.RestoreRole}'", CancellationToken.None)).ShouldBe(0L);
        var bad = Atrium("restore", "--app", "rpa", "--backup", Path.Combine(parent, "missing.atrbak"));
        bad.Code.ShouldBe(1);
        await RestoreWithRecoveryKeyOnly(file, connectionString);

        var index = JsonNode.Parse(File.ReadAllText(Path.Combine(folder, AtriumNames.BackupIndexFile)))!;
        index["backups"]!.AsArray().Count.ShouldBe(1);
        index["backups"]![0]!["verifyState"]!.GetValue<string>().ShouldBe("verified");
        Directory.EnumerateFiles(folder, "*.partial").ShouldBeEmpty();
        Directory.EnumerateFiles(Path.Combine(_root, AtriumPaths.AdminFolder, "backup-work")).ShouldBeEmpty();
        SecondTargetCopiesFinishedBackups();
    }

    private async Task ModelNeedsInstallAndRemove(string parent)
    {
        var folder = Path.Combine(_root, AtriumPaths.SttModelsFolder, "sherpa-onnx-nemo-parakeet-tdt-0.6b-v3-int8");
        Directory.CreateDirectory(folder);
        foreach (var file in new[] { "encoder.int8.onnx", "decoder.int8.onnx", "joiner.int8.onnx", "tokens.txt", "bpe.vocab" })
        {
            File.WriteAllText(Path.Combine(folder, file), "stub");
        }

        var added = Atrium("models", "add", "--app", "rpa", "--model", AtriumNames.ParakeetModel);
        added.Code.ShouldBe(0, added.Output);
        RegistryJson.Parse(File.ReadAllText(Path.Combine(_root, AtriumNames.RegistryFile))).Apps.Single(app => app.Id == "rpa").Models.ShouldBe([AtriumNames.ParakeetModel]);
        var needed = Atrium("models", "remove", "--app", "rpb", "--model", AtriumNames.ParakeetModel);
        needed.Code.ShouldBe(0, needed.Output);
        Directory.Exists(folder).ShouldBeTrue();
        var removed = Atrium("models", "remove", "--app", "rpa", "--model", AtriumNames.ParakeetModel);
        removed.Code.ShouldBe(0, removed.Output);
        Directory.Exists(folder).ShouldBeFalse();
        var url = new Uri(RegistryJson.Parse(File.ReadAllText(Path.Combine(_root, AtriumNames.RegistryFile))).Stt!.Url);
        (await new Atrium.Tool.Speech.HttpSpeechProbe().StatusAsync(new Uri(url, "health"), null, CancellationToken.None)).ShouldBe(System.Net.HttpStatusCode.OK);
    }

    [Test]
    [Order(15)]
    public async Task Unregister_keep_reattach_remove_refused_last_app_removes_atrium_and_ensure_reattaches()
    {
        var parent = Directory.CreateDirectory(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "AtriumIT-" + Guid.NewGuid().ToString("N"))).FullName;
        var installed = InstalledTool();
        var refused = AtriumAt(installed, "remove");
        refused.Code.ShouldBe((int)AtriumExitCode.AppsRegistered, refused.Output);
        refused.Output.ShouldContain("rpa");
        Microsoft.Win32.Registry.LocalMachine.OpenSubKey(ArpKey).ShouldNotBeNull();

        Register(parent, "rpa").Code.ShouldBe(0);
        var connection = File.ReadAllText(Path.Combine(parent, "rpa", SecretNames.ConnectionString));
        var key = File.ReadAllText(Path.Combine(parent, "rpa", SecretNames.BackupKey));
        await using (var data = Npgsql.NpgsqlDataSource.Create(connection))
        {
            await using var create = data.CreateCommand("CREATE TABLE kept_marker (value int); INSERT INTO kept_marker VALUES (42)");
            await create.ExecuteNonQueryAsync();
        }

        await using (var held = new NpgsqlConnection(connection + ";Pooling=false"))
        {
            await held.OpenAsync();
            var unregistered = AtriumAt(installed, "unregister-app", "--app", "rpa");
            unregistered.Code.ShouldBe(0, unregistered.Output);
        }

        var registry = RegistryJson.Parse(File.ReadAllText(Path.Combine(_root, AtriumNames.RegistryFile)));
        registry.Apps.ShouldNotContain(entry => entry.Id == "rpa");
        registry.Retained.ShouldHaveSingleItem().Database.ShouldStartWith("rpa_retained_");
        Directory.EnumerateFiles(Path.Combine(_root, AtriumPaths.BackupsFolder, "rpa"), "*-pre-delete.atrbak").ShouldHaveSingleItem();
        File.Exists(Path.Combine(parent, "rpa", SecretNames.ConnectionString)).ShouldBeFalse();

        Register(parent, "rpa").Code.ShouldBe(0);
        (await MarkerAsync(parent)).ShouldBe(42);
        File.ReadAllText(Path.Combine(parent, "rpa", SecretNames.BackupKey)).ShouldBe(key);

        AtriumAt(installed, "unregister-app", "--app", "rpa").Code.ShouldBe(0);
        foreach (var other in RegistryJson.Parse(File.ReadAllText(Path.Combine(_root, AtriumNames.RegistryFile))).Apps.Select(entry => entry.Id).ToList())
        {
            var result = AtriumAt(installed, "unregister-app", "--app", other, "--delete-data");
            result.Code.ShouldBe(0, result.Output);
        }

        var removed = RegistryJson.Parse(File.ReadAllText(Path.Combine(_root, AtriumNames.RegistryFile)));
        removed.Removed.ShouldBeTrue();
        removed.Retained.ShouldHaveSingleItem().App.ShouldBe("rpa");
        Microsoft.Win32.Registry.LocalMachine.OpenSubKey(ArpKey).ShouldBeNull();
        Sc("query", AtriumNames.PostgresService).ShouldNotBe(0);
        Sc("query", AtriumNames.SpeechService).ShouldNotBe(0);
        File.Exists(installed).ShouldBeFalse();
        var programBase = _root + "-program";
        if (Directory.Exists(programBase))
        {
            Directory.EnumerateFiles(programBase, "*", SearchOption.AllDirectories)
                .ShouldAllBe(file => Path.GetFileName(file).StartsWith("ignore.", StringComparison.Ordinal) && file.EndsWith(".remove", StringComparison.Ordinal),
                    "only the renamed running atrium.exe may stay until the restart");
        }
        File.Exists(Path.Combine(DataDir(), "PG_VERSION")).ShouldBeTrue();

        var ensured = Atrium("ensure", "--payload", _payload);
        ensured.Code.ShouldBe(0, ensured.Output);
        Register(parent, "rpa").Code.ShouldBe(0);
        (await MarkerAsync(parent)).ShouldBe(42);
        File.ReadAllText(Path.Combine(parent, "rpa", SecretNames.BackupKey)).ShouldBe(key);
        Directory.Delete(parent, true);
    }

    private (int Code, string Output) Register(string parent, string app) => Atrium(
        "register-app", "--app", app, "--service-account", @"NT SERVICE\AtriumPostgres", "--service-name", "AtriumPostgres",
        "--secrets-out", Path.Combine(parent, app));

    private static async Task<int> MarkerAsync(string parent)
    {
        await using var data = Npgsql.NpgsqlDataSource.Create(File.ReadAllText(Path.Combine(parent, "rpa", SecretNames.ConnectionString)));
        await using var command = data.CreateCommand("SELECT value FROM kept_marker");
        return (int)(await command.ExecuteScalarAsync())!;
    }

    private static string InstalledTool()
    {
        using var arp = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(ArpKey)!;
        var uninstall = (string)arp.GetValue("UninstallString")!;
        var tool = uninstall[1..uninstall.IndexOf('"', 1)];
        File.Exists(tool).ShouldBeTrue(uninstall);
        return tool;
    }

    private static System.Security.AccessControl.FileSystemSecurity FileSystemSecurityOf(string path) =>
        Directory.Exists(path) ? new DirectoryInfo(path).GetAccessControl() : new FileInfo(path).GetAccessControl();

    private static System.Security.AccessControl.FileSystemRights RightsOf(string folder, System.Security.Principal.SecurityIdentifier sid) =>
        FileSystemSecurityOf(folder)
            .GetAccessRules(true, true, typeof(System.Security.Principal.SecurityIdentifier))
            .Cast<System.Security.AccessControl.FileSystemAccessRule>()
            .Where(rule => rule.IdentityReference == sid && rule.AccessControlType == System.Security.AccessControl.AccessControlType.Allow)
            .Aggregate(default(System.Security.AccessControl.FileSystemRights), (rights, rule) => rights | rule.FileSystemRights)
            & ~System.Security.AccessControl.FileSystemRights.Synchronize;

    private (int Port, NpgsqlPostgresAdmin Admin) ClusterAdmin()
    {
        var registry = JsonNode.Parse(File.ReadAllText(Path.Combine(_root, AtriumNames.RegistryFile)))!;
        var port = registry["postgres"]!["port"]!.GetValue<int>();
        return (port, Admin(port));
    }

    private string DataDir() => Path.Combine(_root, AtriumPaths.PgDataFolder, "19");

    private static string AppConnectionString(int port, AppCredentials app, string database) =>
        new NpgsqlConnectionStringBuilder
        {
            Host = AtriumDefaults.LoopbackAddress,
            Port = port,
            Username = app.Role,
            Password = app.NewPassword,
            Database = database,
            Pooling = false,
        }.ConnectionString;

    private static async Task<object?> AppScalar(int port, AppCredentials app, string database, string sql)
    {
        await using var connection = new NpgsqlConnection(AppConnectionString(port, app, database));
        await connection.OpenAsync();
        await using var command = new NpgsqlCommand(sql, connection);
        return await command.ExecuteScalarAsync();
    }

    private Process StartAtrium(params string[] args) => StartAtrium(args, redirectInput: false);

    private Process StartAtrium(string command, bool redirectInput) => StartAtrium([command], redirectInput);

    private Process StartAtrium(string[] args, bool redirectInput)
    {
        var start = new ProcessStartInfo(Path.Combine(_payload, "tool", "atrium.exe"))
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = redirectInput,
            UseShellExecute = false,
        };
        foreach (var arg in args)
        {
            start.ArgumentList.Add(arg);
        }

        start.Environment["ATRIUM_IT_ROOT"] = _root;
        return Process.Start(start)!;
    }

    private void ClusterFilesBelongToAdministrators()
    {
        var dataDir = Path.Combine(_root, AtriumPaths.PgDataFolder, "19");
        var label = MandatoryLabel.Get(dataDir);
        TestContext.Out.WriteLine($"label of {dataDir}: {label}");
        label.ShouldContain("NW");
        label.ShouldContain(";HI)");
        var me = System.Security.Principal.WindowsIdentity.GetCurrent().User!;
        foreach (var file in new[] { "PG_VERSION", "postgresql.conf", "postgresql.auto.conf", "pg_hba.conf", Path.Combine("global", "pg_control") })
        {
            var security = new FileInfo(Path.Combine(dataDir, file)).GetAccessControl();
            security.GetOwner(typeof(System.Security.Principal.SecurityIdentifier))!.Value.ShouldBe(WellKnownSids.Administrators, file);
            security.GetAccessRules(true, true, typeof(System.Security.Principal.SecurityIdentifier))
                .Cast<System.Security.AccessControl.FileSystemAccessRule>()
                .ShouldAllBe(rule => rule.IdentityReference != me, file);
            security.AreAccessRulesProtected.ShouldBeFalse(file);
        }
    }

    private static void CopyFolder(string source, string target)
    {
        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            var destination = Path.Combine(target, Path.GetRelativePath(source, file));
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(file, destination);
        }
    }

    [Test]
    [Order(3)]
    public async Task Second_ensure_repairs_keeps_port_and_names()
    {
        var registryBefore = JsonNode.Parse(File.ReadAllText(Path.Combine(_root, AtriumNames.RegistryFile)))!;
        var marker = File.ReadAllText(Path.Combine(_root, AtriumPaths.PgDataFolder, "19", AtriumNames.ClusterMarkerFile));

        var (code, output) = Atrium("ensure", "--payload", _payload, "--language", "fr");

        code.ShouldBe(0, output);
        output.ShouldContain("repaired Atrium");
        var registry = JsonNode.Parse(File.ReadAllText(Path.Combine(_root, AtriumNames.RegistryFile)))!;
        registry["installId"]!.GetValue<string>().ShouldBe(registryBefore["installId"]!.GetValue<string>());
        var port = registry["postgres"]!["port"]!.GetValue<int>();
        port.ShouldBe(registryBefore["postgres"]!["port"]!.GetValue<int>());
        File.ReadAllText(Path.Combine(_root, AtriumPaths.PgDataFolder, "19", AtriumNames.ClusterMarkerFile)).ShouldBe(marker);
        ServiceValue(AtriumNames.PostgresService, "DisplayName").ShouldBe("Atrium Datenbank");
        (await Admin(port).ScalarAsync("SELECT 1", CancellationToken.None)).ShouldBe(1);
        ForeignServicesUnchanged();
    }

    [Test]
    [Order(4)]
    public void Public_status_works_without_elevation_and_full_status_needs_it()
    {
        var (publicCode, publicOutput) = AtriumAsBasicUser("status", "--public", "--json");
        var (fullCode, fullOutput) = AtriumAsBasicUser("status");

        publicCode.ShouldBe((int)AtriumExitCode.RecoveryKeyMissing, publicOutput);
        var report = JsonNode.Parse(publicOutput)!;
        report["postgres"]!["state"]!.GetValue<string>().ShouldBe("healthy");
        report["installId"].ShouldBeNull();
        publicOutput.ShouldNotContain(_root.Replace("\\", "\\\\", StringComparison.Ordinal), Case.Insensitive);
        fullCode.ShouldBe((int)AtriumExitCode.Error, fullOutput);
        fullOutput.ShouldContain("administrator rights");
    }

    [Test]
    [Order(5)]
    public void Elevated_status_shows_install_id()
    {
        var (code, output) = Atrium("status", "--json");

        code.ShouldBe((int)AtriumExitCode.RecoveryKeyMissing, output);
        JsonNode.Parse(output)!["installId"].ShouldNotBeNull();
    }

    [Test]
    [Order(6)]
    public void Recovery_key_is_created_interactively_shown_once_and_then_status_exits_0()
    {
        using var process = StartAtrium("rotate-recovery-key", redirectInput: true);
        var seen = new System.Text.StringBuilder();
        var line = new System.Text.StringBuilder();
        string? key = null;
        int next;
        while (key is null && (next = process.StandardOutput.Read()) >= 0)
        {
            seen.Append((char)next);
            if (next == '\n')
            {
                var candidate = line.ToString().Trim();
                key = candidate.Count(character => character == '-') >= 10 ? candidate : null;
                line.Clear();
            }
            else
            {
                line.Append((char)next);
            }
        }

        key.ShouldNotBeNull(seen.ToString());
        process.StandardInput.WriteLine(key[(key.LastIndexOf('-') + 1)..]);
        process.StandardInput.Close();
        var rest = process.StandardOutput.ReadToEnd();
        var error = process.StandardError.ReadToEnd();
        process.WaitForExit(TimeSpan.FromMinutes(2)).ShouldBeTrue();
        process.ExitCode.ShouldBe(0, rest + error);
        _recoveryKey = key;

        var registry = RegistryJson.Parse(File.ReadAllText(Path.Combine(_root, AtriumNames.RegistryFile)));
        registry.Backup.RecoveryKey.State.ShouldBe(RecoveryKeyState.Confirmed);
        File.ReadAllText(Path.Combine(_root, AtriumNames.RegistryFile)).ShouldNotContain(key);
        Directory.EnumerateFiles(Path.Combine(_root, AtriumPaths.LogsFolder), "*", SearchOption.AllDirectories)
            .ShouldAllBe(path => !File.ReadAllText(path).Contains(key, StringComparison.Ordinal));
        var status = Atrium("status", "--json");
        status.Code.ShouldBe(0, status.Output);
    }

    [Test]
    [Order(7)]
    public void Url_scheme_is_registered_for_the_key_helper_without_a_url_placeholder()
    {
        using var root = Microsoft.Win32.RegistryKey.OpenBaseKey(Microsoft.Win32.RegistryHive.LocalMachine, Microsoft.Win32.RegistryView.Registry64);
        using var scheme = root.OpenSubKey(@"SOFTWARE\Classes\atrium-keyhelper");
        scheme.ShouldNotBeNull();
        scheme.GetValue("URL Protocol").ShouldBe(string.Empty);
        using var command = root.OpenSubKey(@"SOFTWARE\Classes\atrium-keyhelper\shell\open\command");
        var line = (string)command!.GetValue(string.Empty)!;
        line.ShouldEndWith("atrium-keyhelper.exe\"");
        line.ShouldNotContain("%");
        File.Exists(line.Trim('"')).ShouldBeTrue();
    }

    [Test]
    [Order(5)]
    public void Nightly_backup_task_exists_runs_as_system_and_calls_backup_all()
    {
        var start = new ProcessStartInfo("schtasks.exe", ["/Query", "/TN", AtriumNames.NightlyTask, "/XML"]) { UseShellExecute = false, RedirectStandardOutput = true };
        using var process = Process.Start(start)!;
        var xml = process.StandardOutput.ReadToEnd();
        process.WaitForExit();

        process.ExitCode.ShouldBe(0, xml);
        xml.ShouldContain("S-1-5-18");
        xml.ShouldContain("backup --all --reason nightly");
        xml.ShouldContain("02:30:00");
        xml.ShouldContain("atrium.exe");
    }

    private (int Code, string Output) AtriumAsBasicUser(params string[] args)
    {
        var folder = Path.Combine(ElevatedTestGate.Root + "-basic", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        var outputFile = Path.Combine(folder, "out.txt");
        var codeFile = Path.Combine(folder, "code.txt");
        var tool = Path.Combine(_payload, "tool", "atrium.exe");
        var script = Path.Combine(folder, "run.cmd");
        File.WriteAllLines(script,
        [
            "@echo off",
            $"set ATRIUM_IT_ROOT={_root}",
            $"\"{tool}\" {string.Join(' ', args)} > \"{outputFile}\" 2>&1",
            $"echo %errorlevel% > \"{codeFile}.tmp\"",
            $"move /y \"{codeFile}.tmp\" \"{codeFile}\" > nul",
        ]);
        var start = new ProcessStartInfo("runas.exe") { UseShellExecute = false };
        start.ArgumentList.Add("/trustlevel:0x20000");
        start.ArgumentList.Add($"cmd /c {script}");
        using (var runas = Process.Start(start)!)
        {
            runas.WaitForExit();
            runas.ExitCode.ShouldBe(0, "runas /trustlevel failed");
        }

        var deadline = DateTime.UtcNow.AddMinutes(1);
        while (!File.Exists(codeFile))
        {
            DateTime.UtcNow.ShouldBeLessThan(deadline, "the basic-user process did not finish");
            Thread.Sleep(200);
        }

        var output = File.ReadAllText(outputFile);
        var code = int.Parse(File.ReadAllText(codeFile).Trim(), System.Globalization.CultureInfo.InvariantCulture);
        TestContext.Out.WriteLine($"basic user: atrium {string.Join(' ', args)} -> {code}\n{output}");
        return (code, output);
    }

    private void ForeignServicesUnchanged()
    {
        foreach (var name in FakeForeignServices)
        {
            ServiceSnapshot(name).ShouldBe(_foreignBefore[name]);
        }
    }

    private NpgsqlPostgresAdmin Admin(int port) =>
        new(port, SecretFile.Read(Path.Combine(_root, AtriumPaths.AdminFolder, AtriumPaths.PgSuperuserFile)));

    private (int Code, string Output) Atrium(params string[] args) => AtriumAt(Path.Combine(_payload, "tool", "atrium.exe"), args);

    private (int Code, string Output) AtriumAt(string tool, params string[] args)
    {
        var start = new ProcessStartInfo(tool)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (var arg in args)
        {
            start.ArgumentList.Add(arg);
        }

        start.Environment["ATRIUM_IT_ROOT"] = _root;
        using var process = Process.Start(start)!;
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        process.WaitForExit();
        var output = stdout.Result + stderr.Result;
        TestContext.Out.WriteLine($"atrium {string.Join(' ', args)} -> {process.ExitCode}\n{output}");
        return (process.ExitCode, output);
    }

    private static int Sc(params string[] args)
    {
        var start = new ProcessStartInfo("sc.exe") { UseShellExecute = false, RedirectStandardOutput = true };
        foreach (var arg in args)
        {
            start.ArgumentList.Add(arg);
        }

        using var process = Process.Start(start)!;
        process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return process.ExitCode;
    }

    private static string ServiceSnapshot(string name)
    {
        using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(ServicesKey + name);
        return key is null
            ? string.Empty
            : string.Join('|', key.GetValueNames().Order(StringComparer.Ordinal).Select(value => value + "=" + Format(key.GetValue(value))));
    }

    private static string Format(object? value) => value is string[] lines ? string.Join(';', lines) : Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty;

    private static object? ServiceValue(string name, string value)
    {
        using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(ServicesKey + name);
        return key?.GetValue(value);
    }
}

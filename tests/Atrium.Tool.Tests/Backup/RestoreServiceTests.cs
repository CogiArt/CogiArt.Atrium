// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Text;
using Atrium.Backup.Format.Recovery;
using Atrium.Tool.Apps;
using Atrium.Tool.Backup;
using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Paths;
using Atrium.Tool.Postgres;
using Atrium.Tool.Registry;
using Atrium.Tool.Restore;
using Atrium.Tool.Tests.Apps;
using Atrium.Tool.Tests.Ensure;
using Atrium.Tool.Tests.Schema;
using Atrium.Tool.Tests.Support;
using Shouldly;

namespace Atrium.Tool.Tests.Backup;

[TestFixture]
[Platform("Win")]
[System.Runtime.Versioning.SupportedOSPlatform("windows")]
public class RestoreServiceTests
{
    private const string App = "pennino";
    private const string Counts = "{\"rows\":{\"public.t\":3},\"largeObjects\":0}";
    private static readonly byte[] Dump = Encoding.UTF8.GetBytes("PGDMP pretend custom format dump");
    private static readonly DateTimeOffset Now = new(2026, 12, 20, 2, 30, 0, TimeSpan.Zero);

    private string _root = null!;
    private TestLog _log = null!;
    private Machine _a = null!;
    private Machine _b = null!;
    private RecoveryKeyPair _recovery = null!;
    private string _backup = null!;
    private FakePostgresAdmin _admin = null!;
    private FakeRestorer _restorer = null!;
    private IReadOnlyList<string> _restoredTables = ["public.t"];
    private long _restoredRows = 3;

    [SetUp]
    public async Task SetUp()
    {
        _root = Directory.CreateTempSubdirectory().FullName;
        _log = new TestLog();
        _recovery = RecoveryKeyPair.Generate();
        _a = new Machine(Path.Combine(_root, "a"), _log, _recovery);
        _b = new Machine(Path.Combine(_root, "b"), _log, _recovery);
        await _a.BackupAsync();
        _backup = Directory.EnumerateFiles(_a.BackupFolder, "*.atrbak").Single();
        _restoredTables = ["public.t"];
        _restoredRows = 3;
        _restorer = new FakeRestorer();
        _admin = new FakePostgresAdmin { Answer = Answer, Column = _ => _restoredTables };
    }

    [TearDown]
    public void TearDown()
    {
        _recovery.Dispose();
        _log.Dispose();
        Directory.Delete(_root, true);
    }

    [Test]
    public async Task Same_machine_restores_through_the_machine_key_and_swaps_by_rename()
    {
        await Service(_a).RunAsync(Options(), null, CancellationToken.None);

        _restorer.Dump.ShouldBe(Dump);
        _restorer.Database.ShouldBe("pennino_restore");
        var statements = _admin.Statements;
        statements.ShouldContain("ALTER DATABASE \"pennino\" RENAME TO \"pennino_prerestore_20261220023000\"");
        statements.ShouldContain("ALTER DATABASE \"pennino_restore\" RENAME TO \"pennino\"");
        statements.IndexOf("ALTER DATABASE \"pennino\" RENAME TO \"pennino_prerestore_20261220023000\"")
            .ShouldBeLessThan(statements.IndexOf("ALTER DATABASE \"pennino_restore\" RENAME TO \"pennino\""));
        statements.ShouldContain($"DROP ROLE IF EXISTS \"{AtriumNames.RestoreRole}\"");
        File.ReadAllText(Path.Combine(_a.DataDir, "pg_hba.conf")).ShouldNotContain("pennino_restore");
        Directory.EnumerateFiles(Path.Combine(_a.Layout.Admin, "restore-work")).ShouldBeEmpty();
    }

    [Test]
    public async Task New_machine_restores_with_the_recovery_key()
    {
        await Service(_b).RunAsync(Options(), _recovery, CancellationToken.None);

        _restorer.Dump.ShouldBe(Dump);
        _admin.Statements.ShouldContain("ALTER DATABASE \"pennino_restore\" RENAME TO \"pennino\"");
    }

    [Test]
    public async Task New_machine_without_a_recovery_key_is_exit_9_and_changes_nothing()
    {
        var failure = await Should.ThrowAsync<AtriumToolException>(() => Service(_b).RunAsync(Options(), null, CancellationToken.None));

        failure.Code.ShouldBe(AtriumExitCode.RecoveryKeyMismatch);
        failure.Message.ShouldContain("--recovery-key-prompt");
        NothingChanged();
    }

    [Test]
    public async Task Wrong_recovery_key_is_exit_9_and_changes_nothing()
    {
        using var other = RecoveryKeyPair.Generate();

        var failure = await Should.ThrowAsync<AtriumToolException>(() => Service(_b).RunAsync(Options(), other, CancellationToken.None));

        failure.Code.ShouldBe(AtriumExitCode.RecoveryKeyMismatch);
        NothingChanged();
    }

    [Test]
    public void Mistyped_recovery_key_is_exit_9_before_any_service_starts()
    {
        var text = RecoveryKeyText.Format(_recovery.Scalar);
        var index = text.IndexOf('-') + 1;
        var mistyped = text[..index] + (text[index] == 'A' ? 'B' : 'A') + text[(index + 1)..];

        Should.Throw<AtriumToolException>(() => RecoveryKeyPrompt.Parse(mistyped)).Code.ShouldBe(AtriumExitCode.RecoveryKeyMismatch);
        Should.Throw<AtriumToolException>(() => RecoveryKeyPrompt.Parse("   ")).Code.ShouldBe(AtriumExitCode.RecoveryKeyMismatch);
        RecoveryKeyPrompt.Parse(text).Fingerprint.ShouldBe(_recovery.Fingerprint);
    }

    [Test]
    public async Task Corrupt_backup_file_is_exit_10_and_changes_nothing()
    {
        var bytes = File.ReadAllBytes(_backup);
        bytes[^10] ^= 0xFF;
        File.WriteAllBytes(_backup, bytes);

        var failure = await Should.ThrowAsync<AtriumToolException>(() => Service(_a).RunAsync(Options(), null, CancellationToken.None));

        failure.Code.ShouldBe(AtriumExitCode.RestoreVerificationFailed);
        NothingChanged();
    }

    [Test]
    public async Task Corrupt_dump_leaves_the_database_unchanged_exit_10()
    {
        _restorer.Failure = new AtriumToolException(AtriumExitCode.Error, "pg_restore failed with exit code 1: invalid archive");

        var failure = await Should.ThrowAsync<AtriumToolException>(() => Service(_a).RunAsync(Options(), null, CancellationToken.None));

        failure.Code.ShouldBe(AtriumExitCode.RestoreVerificationFailed);
        _admin.Statements.ShouldNotContain(sql => sql.Contains("RENAME TO", StringComparison.Ordinal));
        _admin.Statements.ShouldContain("DROP DATABASE IF EXISTS \"pennino_restore\" WITH (FORCE)");
        _admin.Statements.ShouldContain($"DROP ROLE IF EXISTS \"{AtriumNames.RestoreRole}\"");
    }

    [Test]
    public async Task Row_counts_that_differ_from_the_backup_are_exit_10_and_nothing_is_swapped()
    {
        _restoredRows = 2;

        var failure = await Should.ThrowAsync<AtriumToolException>(() => Service(_a).RunAsync(Options(), null, CancellationToken.None));

        failure.Code.ShouldBe(AtriumExitCode.RestoreVerificationFailed);
        failure.Message.ShouldContain("public.t");
        _admin.Statements.ShouldNotContain(sql => sql.Contains("RENAME TO", StringComparison.Ordinal));
        File.ReadAllText(Path.Combine(_a.DataDir, "pg_hba.conf")).ShouldNotContain("pennino_restore");
    }

    [Test]
    public async Task Failed_rename_gives_the_old_database_back_and_allows_connections_again()
    {
        _admin.OnExecute = sql =>
        {
            if (sql == "ALTER DATABASE \"pennino_restore\" RENAME TO \"pennino\"")
            {
                throw new InvalidOperationException("rename failed");
            }
        };

        await Should.ThrowAsync<InvalidOperationException>(() => Service(_a).RunAsync(Options(), null, CancellationToken.None));

        _admin.Statements.ShouldContain("ALTER DATABASE \"pennino_prerestore_20261220023000\" RENAME TO \"pennino\"");
        _admin.Statements.ShouldContain("ALTER DATABASE \"pennino\" ALLOW_CONNECTIONS true");
    }

    [Test]
    public async Task Backup_of_another_app_and_an_unregistered_app_are_refused()
    {
        var other = Options() with { App = AppId.Parse("regista") };

        var failure = await Should.ThrowAsync<AtriumToolException>(() => Service(_a).RunAsync(other, null, CancellationToken.None));

        failure.Message.ShouldContain("not registered");
        NothingChanged();
    }

    private void NothingChanged()
    {
        _admin.Statements.ShouldBeEmpty();
        _restorer.Calls.ShouldBe(0);
    }

    private RestoreOptions Options() => new(AppId.Parse(App), _backup, false);

    private object? Answer(string sql) => sql switch
    {
        _ when sql.Contains("pg_hba_file_rules", StringComparison.Ordinal) => 0L,
        _ when sql.Contains("pg_reload_conf", StringComparison.Ordinal) => true,
        _ when sql.StartsWith("SELECT pg_catalog.count(*) FROM ONLY ", StringComparison.Ordinal) => _restoredRows,
        _ when sql == RestoreSql.LargeObjects => 0L,
        _ => 1,
    };

    private RestoreService Service(Machine machine) => new(
        machine.Layout,
        new RecordingLock(Path.Combine(_root, "p.lock")),
        new RecordingLock(Path.Combine(_root, "b.lock")),
        machine.Store,
        new FakeAclWriter(),
        new BackupOpener(machine.Keys),
        (_, _, _) => _admin,
        _restorer,
        _log.Redactor,
        new FixedClock(Now),
        _log.For<RestoreService>());

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class FakeRestorer : IDatabaseRestorer
    {
        public Exception? Failure { get; set; }

        public int Calls { get; private set; }

        public byte[]? Dump { get; private set; }

        public string? Database { get; private set; }

        public Task RestoreAsync(PostgresSection postgres, string database, string appRole, string restorePassword, string dumpPath, CancellationToken cancellationToken)
        {
            Calls++;
            Database = database;
            Dump = File.ReadAllBytes(dumpPath);
            return Failure is null ? Task.CompletedTask : Task.FromException(Failure);
        }
    }

    private sealed class Machine
    {
        private readonly TestLog _log;
        private readonly XorProtector _protector = new();
        private readonly FakeAclWriter _acl = new();
        private readonly string _root;

        public Machine(string root, TestLog log, RecoveryKeyPair recovery)
        {
            _root = root;
            _log = log;
            Layout = new WindowsAtriumLayout(Path.Combine(root, "data"), Path.Combine(root, "program"));
            Directory.CreateDirectory(Layout.Admin);
            File.WriteAllText(Path.Combine(Layout.Admin, AtriumPaths.PgSuperuserFile), "superuser-password-for-tests-0123456789");
            DataDir = Directory.CreateDirectory(Path.Combine(root, "pgdata")).FullName;
            File.WriteAllText(Path.Combine(DataDir, "pg_hba.conf"), "previous\n");
            BackupFolder = Directory.CreateDirectory(Layout.Backups(AppId.Parse("pennino"))).FullName;
            Directory.CreateDirectory(Path.Combine(BackupFolder, AtriumPaths.AppMadeFolder));
            Store = new RegistryStore(Layout.Root, log.For<RegistryStore>());
            var empty = RegistryJson.Parse(File.ReadAllText(SchemaFiles.SamplePath(SchemaFiles.RegistryEmpty)));
            var entry = new AppEntry("pennino", null, "1.0.0", "pennino", "pennino", "svc", "acct", "pennino", [], DateTimeOffset.UnixEpoch, "0.1.0");
            Store.Write(empty with
            {
                Apps = [entry],
                Postgres = empty.Postgres with { DataDir = DataDir, BinDir = Path.Combine(root, "bin") },
                Backup = empty.Backup with { RecoveryKey = new RecoveryKeyInfo(RecoveryKeyState.Confirmed, recovery.Fingerprint, Convert.ToBase64String(recovery.PublicKey)) },
            });
            Keys = new MachineKeyStore(Layout, _protector, _acl);
        }

        public WindowsAtriumLayout Layout { get; }

        public RegistryStore Store { get; }

        public MachineKeyStore Keys { get; }

        public string DataDir { get; }

        public string BackupFolder { get; }

        public async Task BackupAsync()
        {
            var service = new BackupService(
                Layout,
                new RecordingLock(Path.Combine(_root, "p.lock")),
                new RecordingLock(Path.Combine(_root, "b.lock")),
                Store,
                new FakeSnapshot(),
                Keys,
                new AppKeyStore(Layout, _protector, _acl),
                _acl,
                new FixedClock(Now),
                _log.For<BackupService>());
            await service.RunAsync(null, BackupReasons.PreAppUpdate, CancellationToken.None);
        }
    }

    private sealed class FakeSnapshot : IDatabaseSnapshot
    {
        public Task<SnapshotResult> TakeAsync(AppEntry app, PostgresSection postgres, string dumpPath, CancellationToken cancellationToken)
        {
            File.WriteAllBytes(dumpPath, Dump);
            return Task.FromResult(new SnapshotResult("19.0", "19.0", Encoding.UTF8.GetBytes(Counts)));
        }
    }
}

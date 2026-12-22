// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Text;
using Atrium.Backup.Format.Recovery;
using Atrium.Tool.Apps;
using Atrium.Tool.Backup;
using Atrium.Tool.Constants;
using Atrium.Tool.Paths;
using Atrium.Tool.Platform.Docker;
using Atrium.Tool.Platform.Linux;
using Atrium.Tool.Postgres;
using Atrium.Tool.Processes;
using Atrium.Tool.Registry;
using Atrium.Tool.Speech;
using Atrium.Tool.Tests.Docker;
using Atrium.Tool.Tests.Linux;
using Atrium.Tool.Tests.Schema;
using Atrium.Tool.Tests.Support;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;

namespace Atrium.Tool.Tests.Paths;

[TestFixture]
[Platform("Linux")]
public class LockedWritesUnixTests
{
    private const string App = "appa";
    private const string BackupName = "appa-20260102-030405-nightly" + AtriumNames.BackupFileExtension;
    private const UnixFileMode OwnerOnly = UnixFileMode.UserRead | UnixFileMode.UserWrite;
    private const UnixFileMode PublicRead = OwnerOnly | UnixFileMode.GroupRead | UnixFileMode.OtherRead;
    private static readonly Guid Install = Guid.Parse("6f9619ff-8b86-d011-b42d-00cf4fc964ff");

    private string _directory = null!;

    [SetUp]
    public void SetUp() => _directory = Directory.CreateTempSubdirectory().FullName;

    [TearDown]
    public void TearDown() => Directory.Delete(_directory, true);

    [Test]
    public void Atomic_file_is_private_until_its_content_is_complete_and_then_readable()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var path = InDirectory("file");
        var modes = new List<UnixFileMode>();

        AtomicFile.Write(path, "value"u8.ToArray(), overwrite: true, partial =>
        {
            if (!OperatingSystem.IsWindows())
            {
                modes.Add(File.GetUnixFileMode(partial));
                PrivateFile.AllowEveryoneToRead(partial);
            }
        });

        modes.ShouldBe([OwnerOnly]);
        File.GetUnixFileMode(path).ShouldBe(PublicRead);
    }

    [Test]
    public void Backup_index_stays_readable_for_the_app()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        BackupIndexStore.Write(_directory, new BackupIndexStore.IndexFile(1, App, []));

        File.GetUnixFileMode(InDirectory(AtriumNames.BackupIndexFile)).ShouldBe(PublicRead);
    }

    [Test]
    public void Key_files_are_never_readable_by_others()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var layout = Layout();
        Directory.CreateDirectory(layout.Admin);
        var acl = new FakeAclWriter();
        var protector = new FileModeProtector();

        new AppKeyStore(layout, protector, acl).GetOrCreate(AppId.Parse(App));
        new MachineKeyStore(layout, protector, acl).Current();

        var keys = Directory.GetFiles(layout.Admin, "*.key", SearchOption.AllDirectories);
        keys.Length.ShouldBe(2);
        foreach (var key in keys)
        {
            File.GetUnixFileMode(key).ShouldBe(OwnerOnly);
        }
    }

    [Test]
    public void Docker_connection_string_is_never_readable_by_others()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var target = Directory.CreateDirectory(InDirectory("secrets")).FullName;
        var writer = new DockerSecretsWriter(
            new DockerAtriumLayout(InDirectory("registry"), InDirectory("admin"), InDirectory("data")),
            new FakeUnixPermissions(),
            new FakeMountTable(),
            InDirectory("admin-secret"));

        writer.Write(target, "10001", new Dictionary<string, string> { [SecretNames.ConnectionString] = "value" });

        File.GetUnixFileMode(Path.Combine(target, SecretNames.ConnectionString)).ShouldBe(OwnerOnly);
    }

    [Test]
    public void Speech_client_list_lands_with_its_final_mode()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var layout = Layout();
        Directory.CreateDirectory(layout.Speech);
        var runner = new FakeProcessRunner();
        var clients = new SpeechClientFile(layout, new SpeechUnixAclWriter(runner));

        clients.Set(App, SpeechClientFile.Hash("key"));

        File.GetUnixFileMode(clients.Path).ShouldBe(OwnerOnly | UnixFileMode.GroupRead);
        var owners = runner.Calls.Where(call => call.FileName == "chown").Select(call => call.Arguments[^1]).ToList();
        owners.Count.ShouldBe(2);
        owners[0].ShouldNotBe(clients.Path);
        owners[1].ShouldBe(clients.Path);
    }

    [Test]
    public void Second_target_copy_is_not_stopped_by_a_locked_leftover_partial()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var source = Directory.CreateDirectory(InDirectory("source")).FullName;
        File.WriteAllText(Path.Combine(source, BackupName), "backup");
        var folder = Directory.CreateDirectory(Path.Combine(InDirectory("target"), App)).FullName;
        var partial = Path.Combine(folder, BackupName + AtriumNames.PartialSuffix);
        File.WriteAllText(partial, "leftover");
        using var holder = LockedFile.Hold(partial);

        new SecondTargetCopier(NullLogger<SecondTargetCopier>.Instance).Copy(App, source, InDirectory("target")).ShouldBeTrue();

        var copy = Path.Combine(folder, BackupName);
        File.ReadAllText(copy).ShouldBe("backup");
        File.GetUnixFileMode(copy).ShouldBe(PublicRead);
        File.Exists(partial).ShouldBeFalse();
    }

    [Test]
    public void Cluster_marker_is_replaced_while_the_old_one_is_locked()
    {
        var marker = new ClusterMarker(Install, 19, DateTimeOffset.UnixEpoch);
        marker.Write(_directory);
        using var holder = LockedFile.Hold(InDirectory(AtriumNames.ClusterMarkerFile));

        marker.Write(_directory);

        ClusterMarker.CheckOwnership(_directory, Install).ShouldBe(marker);
    }

    [Test]
    public void Cluster_settings_are_added_while_postgresql_conf_is_locked()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var layout = Layout();
        var runner = new FakeProcessRunner();
        using var log = new TestLog();
        var provisioner = new LinuxClusterProvisioner(
            layout, runner, new FakeSystemd(), TimeProvider.System, log.For<LinuxClusterProvisioner>(), InDirectory("etc-postgresql"), InDirectory("usr-postgresql"));
        var conf = Path.Combine(provisioner.ConfigDir(19), "postgresql.conf");
        FileStream? holder = null;
        runner.Behaviour = (file, _) =>
        {
            if (file == "pg_createcluster")
            {
                Directory.CreateDirectory(layout.PgData(19));
                File.WriteAllText(Path.Combine(layout.PgData(19), "PG_VERSION"), "19");
                Directory.CreateDirectory(provisioner.ConfigDir(19));
                File.WriteAllText(conf, "# stock\n");
                holder = LockedFile.Hold(conf);
            }

            return new ProcessResult(0, string.Empty, string.Empty);
        };

        try
        {
            provisioner.EnsureCluster(Install, 5581, "Atrium Database");
        }
        finally
        {
            holder?.Dispose();
        }

        var text = File.ReadAllText(conf);
        text.ShouldStartWith("# stock\n");
        text.ShouldContain("port = 5581");
        File.GetUnixFileMode(conf).ShouldBe(PublicRead);
    }

    [Test]
    public async Task Backup_file_is_readable_for_the_app_and_is_rewrapped_past_a_locked_leftover_partial()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var layout = Layout();
        Directory.CreateDirectory(layout.Admin);
        Directory.CreateDirectory(layout.Backups(AppId.Parse(App)));
        using var log = new TestLog();
        var store = new RegistryStore(layout.Root, log.For<RegistryStore>());
        var empty = RegistryJson.Parse(File.ReadAllText(SchemaFiles.SamplePath(SchemaFiles.RegistryEmpty)));
        store.Write(empty with { Apps = [new AppEntry(App, null, "1.0.0", App, App, "svc", "acct", App, [], DateTimeOffset.UnixEpoch, "0.1.0")] });
        var acl = new UnixAclWriter();
        var protector = new FileModeProtector();
        var backups = new BackupService(
            layout,
            new RecordingLock(InDirectory("p.lock")),
            new RecordingLock(InDirectory("b.lock")),
            store,
            new FixedSnapshot(),
            new MachineKeyStore(layout, protector, acl),
            new AppKeyStore(layout, protector, acl),
            acl,
            TimeProvider.System,
            log.For<BackupService>());
        await backups.RunAsync(null, BackupReasons.Nightly, CancellationToken.None);
        var backup = Directory.EnumerateFiles(layout.Backups(AppId.Parse(App)), "*" + AtriumNames.BackupFileExtension).Single();
        File.GetUnixFileMode(backup).ShouldBe(PublicRead);
        var partial = backup + AtriumNames.PartialSuffix;
        File.WriteAllText(partial, "leftover");
        using var holder = LockedFile.Hold(partial);
        var output = new StringWriter();

        var report = new RecoveryKeyService(
            layout,
            new RecordingLock(InDirectory("p.lock")),
            new RecordingLock(InDirectory("b.lock")),
            store,
            new MachineKeyStore(layout, protector, acl),
            log.Redactor,
            log.For<RecoveryKeyService>()).CreateOrRotate(new ConfirmingReader(output), output);

        report.NotRewrapped.ShouldBeEmpty();
        report.Rewrapped.Count.ShouldBe(1);
        File.GetUnixFileMode(backup).ShouldBe(PublicRead);
        File.Exists(partial).ShouldBeFalse();
    }

    private LinuxAtriumLayout Layout() =>
        new(InDirectory("etc"), InDirectory("var"), InDirectory("usr"), InDirectory("pg"), InDirectory("atrium.lock"));

    private string InDirectory(string name) => Path.Combine(_directory, name);

    private sealed class ConfirmingReader(StringWriter output) : TextReader
    {
        public override string? ReadLine()
        {
            var key = output.ToString().Split('\n').Select(line => line.Trim()).First(line => line.Count(character => character == RecoveryKeyText.Separator) >= 10);
            return key[(key.LastIndexOf(RecoveryKeyText.Separator) + 1)..];
        }
    }

    private sealed class FixedSnapshot : IDatabaseSnapshot
    {
        public Task<SnapshotResult> TakeAsync(AppEntry app, PostgresSection postgres, string dumpPath, CancellationToken cancellationToken)
        {
            File.WriteAllBytes(dumpPath, "PGDMP"u8.ToArray());
            return Task.FromResult(new SnapshotResult("19.0", "19.0", Encoding.UTF8.GetBytes("{\"rows\":{},\"largeObjects\":0}")));
        }
    }
}

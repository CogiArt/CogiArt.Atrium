// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Text;
using Atrium.Backup.Format.Archive;
using Atrium.Backup.Format.Header;
using Atrium.Backup.Format.Recovery;
using Atrium.Backup.Format.Wraps;
using Atrium.Tool.Apps;
using Atrium.Tool.Backup;
using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Paths;
using Atrium.Tool.Registry;
using Atrium.Tool.Tests.Apps;
using Atrium.Tool.Tests.Schema;
using Atrium.Tool.Tests.Support;
using Shouldly;

namespace Atrium.Tool.Tests.Backup;

[TestFixture]
[Platform("Win")]
[System.Runtime.Versioning.SupportedOSPlatform("windows")]
public class RecoveryKeyServiceTests
{
    private const string App = "pennino";
    private static readonly byte[] Dump = Encoding.UTF8.GetBytes("PGDMP pretend custom format dump");
    private static readonly DateTimeOffset Now = new(2026, 12, 20, 2, 30, 0, TimeSpan.Zero);

    private string _root = null!;
    private WindowsAtriumLayout _layout = null!;
    private TestLog _log = null!;
    private RegistryStore _store = null!;
    private XorProtector _protector = null!;
    private FakeAclWriter _acl = null!;
    private string _folder = null!;

    [SetUp]
    public void SetUp()
    {
        _root = Directory.CreateTempSubdirectory().FullName;
        _layout = new WindowsAtriumLayout(Path.Combine(_root, "data"), Path.Combine(_root, "program"));
        Directory.CreateDirectory(_layout.Admin);
        _log = new TestLog();
        _store = new RegistryStore(_layout.Root, _log.For<RegistryStore>());
        _protector = new XorProtector();
        _acl = new FakeAclWriter();
        _folder = Directory.CreateDirectory(_layout.Backups(AppId.Parse(App))).FullName;
        Directory.CreateDirectory(Path.Combine(_folder, AtriumPaths.AppMadeFolder));
        var empty = RegistryJson.Parse(File.ReadAllText(SchemaFiles.SamplePath(SchemaFiles.RegistryEmpty)));
        _store.Write(empty with { Apps = [new AppEntry(App, null, "1.0.0", App, App, "svc", "acct", App, [], DateTimeOffset.UnixEpoch, "0.1.0")] });
    }

    [TearDown]
    public void TearDown()
    {
        _log.Dispose();
        Directory.Delete(_root, true);
    }

    [Test]
    public async Task Create_shows_the_key_once_stores_only_the_public_half_and_rewraps_existing_backups()
    {
        await MakeBackupAsync();
        var output = new StringWriter();
        var reader = new KeyTyping(output, _ => LastGroupOf(output));

        var report = Service().CreateOrRotate(reader, output);

        var key = KeyIn(output);
        var registry = _store.Read()!;
        registry.Backup.RecoveryKey.State.ShouldBe(RecoveryKeyState.Confirmed);
        using var pair = RecoveryKeyPair.FromScalar(RecoveryKeyText.Parse(key));
        registry.Backup.RecoveryKey.Id.ShouldBe(pair.Fingerprint);
        File.ReadAllText(_layout.RegistryFile).ShouldNotContain(key);
        report.Rewrapped.Count.ShouldBe(1);
        using var file = AtrbakFileReader.Open(File.OpenRead(Directory.EnumerateFiles(_folder, "*.atrbak").Single()));
        var wrap = file.Header.DataKey.Wraps.Single(candidate => candidate.Kind == WrapKinds.Recovery);
        DataKeyWrapOpens(wrap, pair).ShouldBeTrue();
        _log.Sink.AllText.ShouldNotContain(key);
        Directory.EnumerateFiles(_folder, "*.partial").ShouldBeEmpty();
    }

    [Test]
    public void Wrong_confirmation_three_times_creates_nothing()
    {
        var output = new StringWriter();

        var failure = Should.Throw<AtriumToolException>(() => Service().CreateOrRotate(new KeyTyping(output, _ => "WRONG"), output));

        failure.Message.ShouldContain("not confirmed");
        _store.Read()!.Backup.RecoveryKey.State.ShouldBe(RecoveryKeyState.Missing);
    }

    [Test]
    public async Task Rotation_replaces_the_key_and_the_old_key_no_longer_opens_the_backup()
    {
        await MakeBackupAsync();
        var first = new StringWriter();
        Service().CreateOrRotate(new KeyTyping(first, _ => LastGroupOf(first)), first);
        var second = new StringWriter();

        Service().CreateOrRotate(new KeyTyping(second, _ => LastGroupOf(second)), second);

        using var oldPair = RecoveryKeyPair.FromScalar(RecoveryKeyText.Parse(KeyIn(first)));
        using var newPair = RecoveryKeyPair.FromScalar(RecoveryKeyText.Parse(KeyIn(second)));
        using var file = AtrbakFileReader.Open(File.OpenRead(Directory.EnumerateFiles(_folder, "*.atrbak").Single()));
        var wrap = file.Header.DataKey.Wraps.Single(candidate => candidate.Kind == WrapKinds.Recovery);
        DataKeyWrapOpens(wrap, newPair).ShouldBeTrue();
        DataKeyWrapOpens(wrap, oldPair).ShouldBeFalse();
        _store.Read()!.Backup.RecoveryKey.Id.ShouldBe(newPair.Fingerprint);
    }

    [Test]
    public async Task Backup_without_the_machine_key_is_listed_and_left_as_it_is()
    {
        await MakeBackupAsync();
        var path = Directory.EnumerateFiles(_folder, "*.atrbak").Single();
        var before = File.ReadAllBytes(path);
        Directory.Delete(Path.Combine(_layout.Admin, AtriumPaths.MachineKeysFolder), true);
        var output = new StringWriter();

        var report = Service().CreateOrRotate(new KeyTyping(output, _ => LastGroupOf(output)), output);

        report.Rewrapped.ShouldBeEmpty();
        report.NotRewrapped.Count.ShouldBe(1);
        File.ReadAllBytes(path).ShouldBe(before);
        output.ToString().ShouldContain("still need the previous key");
    }

    private static bool DataKeyWrapOpens(KeyWrap wrap, RecoveryKeyPair pair)
    {
        try
        {
            RecoveryWrap.Unwrap(wrap, pair.PrivateKey);
            return true;
        }
        catch (Exception failure) when (failure is InvalidDataException or System.Security.Cryptography.CryptographicException)
        {
            return false;
        }
    }

    private static string KeyIn(StringWriter output) =>
        output.ToString().Split('\n').Select(line => line.Trim()).First(line => line.Count(character => character == RecoveryKeyText.Separator) >= 10);

    private static string LastGroupOf(StringWriter output) => KeyIn(output)[(KeyIn(output).LastIndexOf(RecoveryKeyText.Separator) + 1)..];

    private RecoveryKeyService Service() => new(
        _layout,
        new RecordingLock(Path.Combine(_root, "p.lock")),
        new RecordingLock(Path.Combine(_root, "b.lock")),
        _store,
        new MachineKeyStore(_layout, _protector, _acl),
        _log.Redactor,
        _log.For<RecoveryKeyService>());

    private async Task MakeBackupAsync()
    {
        var service = new BackupService(
            _layout,
            new RecordingLock(Path.Combine(_root, "p.lock")),
            new RecordingLock(Path.Combine(_root, "b.lock")),
            _store,
            new FakeSnapshot(),
            new MachineKeyStore(_layout, _protector, _acl),
            new AppKeyStore(_layout, _protector, _acl),
            _acl,
            new FixedClock(Now),
            _log.For<BackupService>());
        await service.RunAsync(null, BackupReasons.PreAppUpdate, CancellationToken.None);
    }

    private sealed class KeyTyping(StringWriter output, Func<StringWriter, string> answer) : TextReader
    {
        public override string? ReadLine() => answer(output);
    }

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class FakeSnapshot : IDatabaseSnapshot
    {
        public Task<SnapshotResult> TakeAsync(AppEntry app, PostgresSection postgres, string dumpPath, CancellationToken cancellationToken)
        {
            File.WriteAllBytes(dumpPath, Dump);
            return Task.FromResult(new SnapshotResult("19.0", "19.0", Encoding.UTF8.GetBytes("{\"rows\":{},\"largeObjects\":0}")));
        }
    }
}

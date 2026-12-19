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
using Atrium.Tool.Tests.Logging;
using Atrium.Tool.Tests.Schema;
using Atrium.Tool.Tests.Support;
using Shouldly;

namespace Atrium.Tool.Tests.Backup;

[TestFixture]
[Platform("Win")]
[System.Runtime.Versioning.SupportedOSPlatform("windows")]
public class BackupServiceTests
{
    private const string App = "pennino";
    private static readonly byte[] Dump = Encoding.UTF8.GetBytes("PGDMP pretend custom format dump");

    private string _root = null!;
    private WindowsAtriumLayout _layout = null!;
    private TestLog _log = null!;
    private RegistryStore _store = null!;
    private FakeSnapshot _snapshot = null!;
    private XorProtector _protector = null!;
    private FakeAclWriter _acl = null!;
    private DateTimeOffset _now;
    private string _folder = null!;

    [SetUp]
    public void SetUp()
    {
        _root = Directory.CreateTempSubdirectory().FullName;
        _layout = new WindowsAtriumLayout(Path.Combine(_root, "data"), Path.Combine(_root, "program"));
        Directory.CreateDirectory(_layout.Admin);
        _log = new TestLog();
        _store = new RegistryStore(_layout.Root, _log.For<RegistryStore>());
        _snapshot = new FakeSnapshot();
        _protector = new XorProtector();
        _acl = new FakeAclWriter();
        _now = new DateTimeOffset(2026, 12, 20, 2, 30, 0, TimeSpan.Zero);
        _folder = Directory.CreateDirectory(_layout.Backups(AppId.Parse(App))).FullName;
        Directory.CreateDirectory(Path.Combine(_folder, AtriumPaths.AppMadeFolder));
        Save(null);
    }

    [TearDown]
    public void TearDown()
    {
        _log.Dispose();
        Directory.Delete(_root, true);
    }

    [Test]
    public async Task Backup_file_opens_with_the_machine_key_the_recovery_key_and_the_app_key()
    {
        using var recovery = RecoveryKeyPair.Generate();
        Save(null, new RecoveryKeyInfo(RecoveryKeyState.Confirmed, recovery.Fingerprint, Convert.ToBase64String(recovery.PublicKey)));

        await Service().RunAsync(null, BackupReasons.Nightly, CancellationToken.None);

        var file = Directory.EnumerateFiles(_folder, "*.atrbak").Single();
        Path.GetFileName(file).ShouldBe("pennino-20261220-023000-nightly.atrbak");
        using var reader = AtrbakFileReader.Open(File.OpenRead(file));
        var machine = reader.Header.DataKey.Wraps.Single(wrap => wrap.Kind == WrapKinds.Machine);
        var keys = new[]
        {
            DataKeyWrap.Unwrap(machine, new MachineKeyStore(_layout, _protector, _acl).Find(machine.KeyId)!),
            RecoveryWrap.Unwrap(reader.Header.DataKey.Wraps.Single(wrap => wrap.Kind == WrapKinds.Recovery), recovery.PrivateKey),
            DataKeyWrap.Unwrap(reader.Header.DataKey.Wraps.Single(wrap => wrap.Kind == WrapKinds.App), new AppKeyStore(_layout, _protector, _acl).GetOrCreate(AppId.Parse(App))),
        };
        foreach (var key in keys)
        {
            Extract(reader, 0, key).ShouldBe(Dump);
            Encoding.UTF8.GetString(Extract(reader, 1, key)).ShouldContain("rows");
        }

        reader.Header.Sections.Select(section => section.Kind).ShouldBe(["dump", "counts"]);
        var index = BackupIndexStore.Read(_folder, App);
        var entry = index.Backups.ShouldHaveSingleItem();
        entry.VerifyState.ShouldBe(BackupIndexStore.Verified);
        entry.Wraps.ShouldBe([WrapKinds.Machine, WrapKinds.Recovery, WrapKinds.App], ignoreOrder: true);
        Directory.EnumerateFiles(Path.Combine(_layout.Admin, "backup-work")).ShouldBeEmpty();
        Directory.EnumerateFiles(_folder, "*.partial").ShouldBeEmpty();
    }

    [Test]
    public async Task Without_a_confirmed_recovery_key_the_wraps_are_machine_and_app()
    {
        await Service().RunAsync(null, BackupReasons.Nightly, CancellationToken.None);

        using var reader = AtrbakFileReader.Open(File.OpenRead(Directory.EnumerateFiles(_folder, "*.atrbak").Single()));
        reader.Header.DataKey.Wraps.Select(wrap => wrap.Kind).ShouldBe([WrapKinds.Machine, WrapKinds.App], ignoreOrder: true);
    }

    [Test]
    public async Task Keyring_and_certificate_are_sections_and_the_app_cannot_open_the_certificate()
    {
        var keyring = Directory.CreateDirectory(Path.Combine(_root, "keyring")).FullName;
        File.WriteAllText(Path.Combine(keyring, "key-1.xml"), "<key/>");
        var certificate = Path.Combine(_root, "cert.pfx");
        var password = Path.Combine(_root, "cert.pw");
        File.WriteAllText(certificate, "pfx");
        File.WriteAllText(password, "pw");
        Save(new AppEntryOptions(keyring, certificate, password));

        await Service().RunAsync(null, BackupReasons.Nightly, CancellationToken.None);

        using var reader = AtrbakFileReader.Open(File.OpenRead(Directory.EnumerateFiles(_folder, "*.atrbak").Single()));
        reader.Header.Sections.Select(section => section.Kind).ShouldBe(["dump", "counts", "keyring", "certificate"]);
        reader.Header.CertificateKey!.Wraps.ShouldAllBe(wrap => wrap.Kind != WrapKinds.App);
        var machineKey = new MachineKeyStore(_layout, _protector, _acl).Current();
        var certificateKey = DataKeyWrap.Unwrap(reader.Header.CertificateKey.Wraps.Single(wrap => wrap.Kind == WrapKinds.Machine), machineKey.Key);
        using var zip = new System.IO.Compression.ZipArchive(new MemoryStream(Extract(reader, 3, certificateKey)));
        zip.Entries.Select(entry => entry.FullName).ShouldBe(["certificate", "password"]);
        var appKey = DataKeyWrap.Unwrap(reader.Header.DataKey.Wraps.Single(wrap => wrap.Kind == WrapKinds.App), new AppKeyStore(_layout, _protector, _acl).GetOrCreate(AppId.Parse(App)));
        Should.Throw<System.Security.Cryptography.CryptographicException>(() => Extract(reader, 3, appKey));
    }

    [Test]
    public async Task Junction_in_the_keyring_folder_is_not_followed()
    {
        var keyring = Directory.CreateDirectory(Path.Combine(_root, "keyring")).FullName;
        var secret = Directory.CreateDirectory(Path.Combine(_root, "secret")).FullName;
        File.WriteAllText(Path.Combine(secret, "superuser-password"), "TOPSECRET");
        File.WriteAllText(Path.Combine(keyring, "real.xml"), "real");
        Junction(Path.Combine(keyring, "link"), secret);
        Save(new AppEntryOptions(keyring, null, null));

        await Service().RunAsync(null, BackupReasons.Nightly, CancellationToken.None);

        using var reader = AtrbakFileReader.Open(File.OpenRead(Directory.EnumerateFiles(_folder, "*.atrbak").Single()));
        var key = DataKeyWrap.Unwrap(reader.Header.DataKey.Wraps.Single(wrap => wrap.Kind == WrapKinds.Machine), new MachineKeyStore(_layout, _protector, _acl).Current().Key);
        var packed = Extract(reader, 2, key);
        using var zip = new System.IO.Compression.ZipArchive(new MemoryStream(packed));
        zip.Entries.Select(entry => entry.FullName).ShouldBe(["real.xml"]);
        Encoding.UTF8.GetString(packed).ShouldNotContain("TOPSECRET");
        Directory.Delete(Path.Combine(keyring, "link"));
    }

    [Test]
    public async Task Failed_snapshot_leaves_older_backups_the_index_and_the_last_night_untouched()
    {
        await Service().RunAsync(null, BackupReasons.Nightly, CancellationToken.None);
        var before = Directory.EnumerateFiles(_folder).Select(path => (path, File.ReadAllBytes(path))).ToList();
        var lastNightly = _store.Read()!.Backup.LastNightlySuccess;
        _now = _now.AddDays(30);
        _snapshot.Failure = new IOException("There is not enough space on the disk.", unchecked((int)0x80070070));

        var failure = await Should.ThrowAsync<AtriumToolException>(() => Service().RunAsync(null, BackupReasons.Nightly, CancellationToken.None));

        failure.Message.ShouldContain(App);
        Directory.EnumerateFiles(_folder).Select(path => (path, File.ReadAllBytes(path))).ShouldBe(before, comparer: new BytesComparer());
        Directory.EnumerateFiles(_folder, "*.partial").ShouldBeEmpty();
        Directory.EnumerateFiles(Path.Combine(_layout.Admin, "backup-work")).ShouldBeEmpty();
        _store.Read()!.Backup.LastNightlySuccess.ShouldBe(lastNightly);
    }

    [Test]
    public async Task Nightly_for_all_apps_records_the_last_success_and_a_single_app_run_does_not()
    {
        await Service().RunAsync([AppId.Parse(App)], BackupReasons.PreAppUpdate, CancellationToken.None);
        _store.Read()!.Backup.LastNightlySuccess.ShouldBeNull();
        _now = _now.AddMinutes(5);

        await Service().RunAsync(null, BackupReasons.Nightly, CancellationToken.None);

        _store.Read()!.Backup.LastNightlySuccess.ShouldBe(_now);
    }

    [Test]
    public async Task Old_nightlies_are_pruned_after_a_successful_backup_and_the_index_follows()
    {
        var old = new BackupFileName(App, _now.AddDays(-30), BackupReasons.Nightly);
        File.WriteAllText(Path.Combine(_folder, old.FileName), "x");

        await Service().RunAsync(null, BackupReasons.Nightly, CancellationToken.None);

        File.Exists(Path.Combine(_folder, old.FileName)).ShouldBeFalse();
        BackupIndexStore.Read(_folder, App).Backups.ShouldHaveSingleItem().File.ShouldBe("pennino-20261220-023000-nightly.atrbak");
    }

    [Test]
    public async Task Index_is_rebuilt_from_file_names_and_ignores_what_an_app_wrote_in_the_header_or_index()
    {
        File.WriteAllText(Path.Combine(_folder, "index.json"), "{ broken");
        File.WriteAllText(Path.Combine(_folder, "evil-20261219-020000-nightly.atrbak"), "x");

        await Service().RunAsync(null, BackupReasons.Nightly, CancellationToken.None);

        BackupIndexStore.Read(_folder, App).Backups.Select(entry => entry.File).ShouldBe(["pennino-20261220-023000-nightly.atrbak"]);
    }

    [Test]
    public void Unknown_reason_and_app_made_are_usage_errors_and_nothing_is_backed_up()
    {
        Should.Throw<AtriumToolException>(() => Service().RunAsync(null, "whenever", CancellationToken.None)).Code.ShouldBe(AtriumExitCode.Usage);
        Should.Throw<AtriumToolException>(() => Service().RunAsync(null, BackupReasons.AppMade, CancellationToken.None)).Code.ShouldBe(AtriumExitCode.Usage);
        _snapshot.Calls.ShouldBe(0);
    }

    [Test]
    public async Task Log_contains_no_key_material()
    {
        await Service().RunAsync(null, BackupReasons.Nightly, CancellationToken.None);

        var machine = Convert.ToBase64String(new MachineKeyStore(_layout, _protector, _acl).Current().Key);
        var app = Convert.ToBase64String(new AppKeyStore(_layout, _protector, _acl).GetOrCreate(AppId.Parse(App)));
        var text = _log.Sink.AllText;
        text.ShouldNotContain(machine);
        text.ShouldNotContain(app);
    }

    private BackupService Service() => new(
        _layout,
        new RecordingLock(Path.Combine(_root, "provisioning.lock")),
        new RecordingLock(Path.Combine(_root, "backup.lock")),
        _store,
        _snapshot,
        new MachineKeyStore(_layout, _protector, _acl),
        new AppKeyStore(_layout, _protector, _acl),
        _acl,
        new FixedClock(() => _now),
        _log.For<BackupService>());

    private void Save(AppEntryOptions? options, RecoveryKeyInfo? recovery = null)
    {
        var empty = RegistryJson.Parse(File.ReadAllText(SchemaFiles.SamplePath(SchemaFiles.RegistryEmpty)));
        var entry = new AppEntry(App, null, "1.0.0", App, App, "svc", "acct", App, [], DateTimeOffset.UnixEpoch, "0.1.0", options?.Keyring, options?.Certificate, options?.Password);
        _store.Write(empty with
        {
            Apps = [entry],
            Backup = empty.Backup with { RecoveryKey = recovery ?? empty.Backup.RecoveryKey },
        });
    }

    private static byte[] Extract(AtrbakFileReader reader, int index, byte[] key)
    {
        using var plain = new MemoryStream();
        reader.ExtractSection(index, key, plain);
        return plain.ToArray();
    }

    private static void Junction(string link, string target)
    {
        using var process = System.Diagnostics.Process.Start(
            new System.Diagnostics.ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{target}\"") { UseShellExecute = false, CreateNoWindow = true })!;
        process.WaitForExit();
    }

    private sealed record AppEntryOptions(string? Keyring, string? Certificate, string? Password);

    private sealed class FixedClock(Func<DateTimeOffset> now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now();
    }

    private sealed class BytesComparer : IEqualityComparer<(string Path, byte[] Bytes)>
    {
        public bool Equals((string Path, byte[] Bytes) left, (string Path, byte[] Bytes) right) => left.Path == right.Path && left.Bytes.SequenceEqual(right.Bytes);

        public int GetHashCode((string Path, byte[] Bytes) value) => value.Path.GetHashCode(StringComparison.Ordinal);
    }

    private sealed class FakeSnapshot : IDatabaseSnapshot
    {
        public Exception? Failure { get; set; }

        public int Calls { get; private set; }

        public Task<SnapshotResult> TakeAsync(AppEntry app, PostgresSection postgres, string dumpPath, CancellationToken cancellationToken)
        {
            Calls++;
            if (Failure is not null)
            {
                File.WriteAllBytes(dumpPath, Dump);
                throw Failure;
            }

            File.WriteAllBytes(dumpPath, Dump);
            return Task.FromResult(new SnapshotResult("19.0", "19.0", Encoding.UTF8.GetBytes("{\"rows\":{\"public.t\":3},\"largeObjects\":0}")));
        }
    }
}

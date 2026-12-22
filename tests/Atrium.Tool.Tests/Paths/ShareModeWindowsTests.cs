// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Apps;
using Atrium.Tool.Backup;
using Atrium.Tool.Constants;
using Atrium.Tool.Paths;
using Atrium.Tool.Registry;
using Atrium.Tool.Speech;
using Atrium.Tool.Tests.Schema;
using Atrium.Tool.Tests.Support;
using Shouldly;

namespace Atrium.Tool.Tests.Paths;

/// <summary>
/// Records a known limit, not a wanted behaviour: on Windows, an open handle that asks for read access only can deny the tool its
/// read or its replacement of a file. Share modes cannot be bypassed; see docs/release-readiness.md. A change that removes the limit
/// has to change these tests.
/// </summary>
[TestFixture]
[Platform("Win")]
public class ShareModeWindowsTests
{
    private const string App = "appa";

    private string _directory = null!;
    private TestLog _log = null!;
    private RegistryStore _store = null!;

    private string MainFile => Path.Combine(_directory, AtriumNames.RegistryFile);

    private string BakFile => Path.Combine(_directory, AtriumNames.RegistryBackupFile);

    [SetUp]
    public void SetUp()
    {
        _directory = Directory.CreateTempSubdirectory().FullName;
        _log = new TestLog();
        _store = new RegistryStore(_directory, _log.For<RegistryStore>());
        _store.Write(Sample());
        _store.Write(Sample());
    }

    [TearDown]
    public void TearDown()
    {
        _log.Dispose();
        Directory.Delete(_directory, true);
    }

    [Test]
    public void A_read_only_handle_that_shares_nothing_fails_every_registry_read_even_with_a_good_backup()
    {
        using var holder = Hold(MainFile, FileShare.None);

        Should.Throw<IOException>(() => _store.Read());
    }

    [Test]
    public void A_read_only_handle_that_shares_nothing_fails_every_registry_write()
    {
        using var holder = Hold(MainFile, FileShare.None);

        Should.Throw<IOException>(() => _store.Write(Sample()));
    }

    [Test]
    public void Holding_only_the_backup_leaves_reads_working_and_fails_writes()
    {
        using var holder = Hold(BakFile, FileShare.None);

        _store.Read().ShouldNotBeNull();
        Should.Throw<IOException>(() => _store.Write(Sample()));
    }

    [Test]
    public void An_ordinary_reader_that_does_not_share_delete_already_fails_registry_writes()
    {
        using var reader = Hold(MainFile, FileShare.Read);

        _store.Read().ShouldNotBeNull();
        var failure = Should.Throw<Exception>(() => _store.Write(Sample()));

        (failure is IOException or UnauthorizedAccessException).ShouldBeTrue(failure.GetType().Name);
        _store.Read().ShouldNotBeNull();
    }

    [Test]
    public void The_backup_index_can_be_held_against_read_and_replacement()
    {
        var index = new BackupIndexStore.IndexFile(1, App, []);
        BackupIndexStore.Write(_directory, index);
        using var holder = Hold(Path.Combine(_directory, AtriumNames.BackupIndexFile), FileShare.None);

        Should.Throw<IOException>(() => BackupIndexStore.Read(_directory, App));
        var failure = Should.Throw<Exception>(() => BackupIndexStore.Write(_directory, index));
        (failure is IOException or UnauthorizedAccessException).ShouldBeTrue(failure.GetType().Name);
    }

    [Test]
    public void The_speech_client_list_can_be_held_against_read()
    {
        var layout = new WindowsAtriumLayout(Path.Combine(_directory, "data"), Path.Combine(_directory, "program"));
        Directory.CreateDirectory(layout.Speech);
        var clients = new SpeechClientFile(layout, new FakeAclWriter());
        clients.Set(App, SpeechClientFile.Hash("key"));
        using var holder = Hold(clients.Path, FileShare.None);

        Should.Throw<IOException>(() => clients.Matches(App, "key"));
    }

    [Test]
    public void An_app_secret_can_be_held_against_replacement()
    {
        var path = Path.Combine(_directory, SecretNames.ConnectionString);
        File.WriteAllText(path, "old");
        using var holder = Hold(path, FileShare.None);

        var failure = Should.Throw<Exception>(() => AtomicFile.Write(path, "new"u8.ToArray(), overwrite: true));

        (failure is IOException or UnauthorizedAccessException).ShouldBeTrue(failure.GetType().Name);
    }

    private static FileStream Hold(string path, FileShare share) => new(path, FileMode.Open, FileAccess.Read, share);

    private static AtriumRegistry Sample() => RegistryJson.Parse(File.ReadAllText(SchemaFiles.SamplePath(SchemaFiles.RegistryEmpty)));
}

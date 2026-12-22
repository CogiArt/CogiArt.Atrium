// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Backup;
using Atrium.Tool.Constants;
using Atrium.Tool.Paths;
using Atrium.Tool.Platform.Docker;
using Atrium.Tool.Platform.Linux;
using Atrium.Tool.Postgres;
using Atrium.Tool.Secrets;
using Atrium.Tool.Speech;
using Atrium.Tool.Tests.Docker;
using Atrium.Tool.Tests.Support;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;

namespace Atrium.Tool.Tests.Paths;

[TestFixture]
[Platform("Linux")]
public class LockedFileReadersUnixTests
{
    private const string App = "appa";

    private string _directory = null!;

    [SetUp]
    public void SetUp() => _directory = Directory.CreateTempSubdirectory().FullName;

    [TearDown]
    public void TearDown() => Directory.Delete(_directory, true);

    [Test]
    public void Secret_file_is_read_while_locked()
    {
        var path = InDirectory("token");
        SecretFile.Write(path, "value");
        using var holder = LockedFile.Hold(path);

        SecretFile.Read(path).ShouldBe("value");
    }

    [Test]
    public void Docker_app_secret_is_read_while_locked_and_keeps_the_size_limit()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var path = InDirectory("secret");
        File.WriteAllText(path, "value");
        var writer = new DockerSecretsWriter(
            new DockerAtriumLayout(InDirectory("registry"), InDirectory("admin"), InDirectory("data")),
            new FakeUnixPermissions(),
            new FakeMountTable(),
            InDirectory("admin-secret"));
        using (LockedFile.Hold(path))
        {
            writer.Read(_directory, "secret").ShouldBe("value");
        }

        File.WriteAllText(path, new string('x', 5000));
        writer.Read(_directory, "secret").ShouldBeNull();
    }

    [Test]
    public void Speech_client_list_is_read_while_locked()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var layout = new LinuxAtriumLayout(InDirectory("etc"), InDirectory("var"), InDirectory("usr"), InDirectory("pg"), InDirectory("atrium.lock"));
        Directory.CreateDirectory(layout.Speech);
        var clients = new SpeechClientFile(layout, new SpeechUnixAclWriter(new FakeProcessRunner()));
        File.WriteAllText(clients.Path, $"{App} {SpeechClientFile.Hash("key")}\n");
        using var holder = LockedFile.Hold(clients.Path);

        clients.Matches(App, "key").ShouldBeTrue();
    }

    [Test]
    public void Backup_index_is_read_while_locked()
    {
        BackupIndexStore.Write(_directory, new BackupIndexStore.IndexFile(1, App, []));
        using var holder = LockedFile.Hold(InDirectory(AtriumNames.BackupIndexFile));

        BackupIndexStore.Read(_directory, App).App.ShouldBe(App);
    }

    [Test]
    public void Pg_hba_is_read_while_locked()
    {
        var path = InDirectory(HbaFile.FileName);
        File.WriteAllText(path, "rules");
        using var holder = LockedFile.Hold(path);

        HbaFile.Read(_directory).ShouldNotBeEmpty();
    }

    [Test]
    public void Cluster_marker_is_read_while_locked()
    {
        var installId = Guid.NewGuid();
        new ClusterMarker(installId, 19, DateTimeOffset.UnixEpoch).Write(_directory);
        using var holder = LockedFile.Hold(InDirectory(AtriumNames.ClusterMarkerFile));

        ClusterMarker.CheckOwnership(_directory, installId).ShouldNotBeNull();
    }

    [Test]
    public void Second_target_gets_a_locked_backup()
    {
        var source = InDirectory("source");
        Directory.CreateDirectory(source);
        var name = "appa-20260102-030405-nightly" + AtriumNames.BackupFileExtension;
        var path = Path.Combine(source, name);
        File.WriteAllText(path, "backup");
        BackupFileName.TryParse(name).ShouldNotBeNull();
        using var holder = LockedFile.Hold(path);

        new SecondTargetCopier(NullLogger<SecondTargetCopier>.Instance).Copy(App, source, InDirectory("target")).ShouldBeTrue();

        File.ReadAllText(Path.Combine(InDirectory("target"), App, name)).ShouldBe("backup");
    }

    private string InDirectory(string name) => Path.Combine(_directory, name);
}

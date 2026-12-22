// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Constants;
using Atrium.Tool.Registry;
using Atrium.Tool.Tests.Schema;
using Atrium.Tool.Tests.Support;
using Shouldly;

namespace Atrium.Tool.Tests.Registry;

[TestFixture]
[Platform("Linux")]
public class RegistryStoreUnixTests
{
    private const UnixFileMode OwnerOnly = UnixFileMode.UserRead | UnixFileMode.UserWrite;
    private const UnixFileMode PublicRead = OwnerOnly | UnixFileMode.GroupRead | UnixFileMode.OtherRead;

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
    }

    [TearDown]
    public void TearDown()
    {
        _log.Dispose();
        Directory.Delete(_directory, true);
    }

    [Test]
    public void Read_works_while_another_handle_holds_the_registry_locked()
    {
        _store.Write(Sample());
        using var holder = Hold(MainFile);

        _store.Read().ShouldBeEquivalentTo(Sample());
        _store.LastReadFromBackup.ShouldBeFalse();
    }

    [Test]
    public void Write_and_read_work_while_the_registry_and_its_backup_are_locked()
    {
        _store.Write(Sample());
        _store.Write(Sample());
        using var mainHolder = Hold(MainFile);
        using var bakHolder = Hold(BakFile);

        _store.Write(Sample());
        _store.Write(Sample());

        _store.Read().ShouldBeEquivalentTo(Sample());
    }

    [Test]
    public void Locked_backup_still_serves_as_the_fallback()
    {
        _store.Write(Sample());
        _store.Write(Sample());
        File.WriteAllText(MainFile, "{");
        using var holder = Hold(BakFile);

        _store.Read().ShouldBeEquivalentTo(Sample());
        _store.LastReadFromBackup.ShouldBeTrue();
    }

    [Test]
    public void Written_files_are_readable_by_everyone_and_writable_by_the_owner_only()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        _store.Write(Sample());
        File.SetUnixFileMode(MainFile, OwnerOnly);
        _store.Write(Sample());

        File.GetUnixFileMode(MainFile).ShouldBe(PublicRead);
        _store.Write(Sample());
        File.GetUnixFileMode(BakFile).ShouldBe(PublicRead);
    }

    [Test]
    public void The_file_hook_sees_the_final_mode()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var modes = new List<UnixFileMode>();
        var store = new RegistryStore(_directory, _log.For<RegistryStore>(), path =>
        {
            if (!OperatingSystem.IsWindows())
            {
                modes.Add(File.GetUnixFileMode(path));
            }
        });

        store.Write(Sample());

        modes.ShouldBe([PublicRead]);
    }

    [Test]
    public void Registry_without_read_permission_is_reported_as_access_denied()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        if (Environment.IsPrivilegedProcess)
        {
            Assert.Ignore("Root reads every file.");
        }

        _store.Write(Sample());
        File.SetUnixFileMode(MainFile, UnixFileMode.None);

        Should.Throw<UnauthorizedAccessException>(() => _store.Read());
    }

    private static FileStream Hold(string path)
    {
        var holder = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None);
        Should.Throw<IOException>(() => File.ReadAllText(path));
        return holder;
    }

    private static AtriumRegistry Sample() => RegistryJson.Parse(File.ReadAllText(SchemaFiles.SamplePath(SchemaFiles.RegistryEmpty)));
}

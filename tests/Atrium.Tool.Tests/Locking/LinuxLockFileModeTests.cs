// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Constants;
using Atrium.Tool.Locking;
using Shouldly;

namespace Atrium.Tool.Tests.Locking;

[TestFixture]
[Platform("Linux")]
public class LinuxLockFileModeTests
{
    private const UnixFileMode OwnerOnly = UnixFileMode.UserRead | UnixFileMode.UserWrite;
    private static readonly TimeSpan Wait = TimeSpan.FromMilliseconds(200);

    private string _directory = null!;

    private string LockFile => Path.Combine(_directory, AtriumPaths.LockFile);

    [SetUp]
    public void SetUp() => _directory = Directory.CreateTempSubdirectory().FullName;

    [TearDown]
    public void TearDown() => Directory.Delete(_directory, true);

    [Test]
    public void New_lock_file_can_be_opened_by_its_owner_only()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        using var held = new LinuxProvisioningLock(LockFile).Acquire(Wait);

        File.GetUnixFileMode(LockFile).ShouldBe(OwnerOnly);
    }

    [Test]
    public void Existing_lock_file_is_closed_to_others()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        File.WriteAllText(LockFile, string.Empty);
        File.SetUnixFileMode(LockFile, OwnerOnly | UnixFileMode.GroupRead | UnixFileMode.OtherRead);

        using var held = new LinuxProvisioningLock(LockFile).Acquire(Wait);

        File.GetUnixFileMode(LockFile).ShouldBe(OwnerOnly);
    }
}

// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Platform.Docker;
using Shouldly;

namespace Atrium.Tool.Tests.Docker;

[TestFixture]
public class ProcMountTableTests
{
    private const string MountInfo =
        "1530 1203 0:136 / / rw,relatime master:400 - overlay overlay rw\n"
        + "1560 1530 8:1 /var/lib/docker/volumes/appa/_data /atrium/secrets/appa rw,relatime - ext4 /dev/sda1 rw\n"
        + "1561 1530 8:1 /var/lib/docker/volumes/b/_data /atrium/with\\040space rw,relatime shared:7 - ext4 /dev/sda1 rw\n";

    private string _file = null!;

    [SetUp]
    public void SetUp()
    {
        _file = Path.GetTempFileName();
        File.WriteAllText(_file, MountInfo);
    }

    [TearDown]
    public void TearDown() => File.Delete(_file);

    [TestCase("/atrium/secrets/appa", true)]
    [TestCase("/atrium/secrets/appa/", true)]
    [TestCase("/atrium/with space", true)]
    [TestCase("/", true)]
    [TestCase("/atrium/secrets", false)]
    [TestCase("/atrium/secrets/appa/sub", false)]
    [TestCase("/var/lib/docker/volumes/appa/_data", false)]
    public void Only_listed_mount_points_count(string path, bool expected)
    {
        new ProcMountTable(_file).IsMountPoint(path).ShouldBe(expected);
    }
}

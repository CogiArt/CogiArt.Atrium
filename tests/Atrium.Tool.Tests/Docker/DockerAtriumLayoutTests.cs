// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Platform.Docker;
using Shouldly;

namespace Atrium.Tool.Tests.Docker;

[TestFixture]
public class DockerAtriumLayoutTests
{
    [Test]
    public void Lock_files_lie_in_the_admin_volume_that_no_app_mounts()
    {
        var layout = new DockerAtriumLayout("registry", "admin", "data");

        foreach (var file in new[] { layout.LockFile, layout.ModelsLockFile, layout.BackupLockFile })
        {
            Path.GetDirectoryName(file).ShouldBe("admin");
        }
    }
}

// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Apps;
using Atrium.Tool.Paths;
using Shouldly;

namespace Atrium.Tool.Tests.Linux;

[TestFixture]
public class LinuxAtriumLayoutTests
{
    private static string Slash(string path) => path.Replace('\\', '/');

    [Test]
    public void Production_paths_follow_the_spec_table()
    {
        var layout = LinuxAtriumLayout.Production();

        Slash(layout.RegistryFile).ShouldBe("/etc/atrium/atrium.json");
        Slash(layout.Admin).ShouldBe("/etc/atrium/admin");
        Slash(layout.PgData(19)).ShouldBe("/var/lib/postgresql/19/atrium");
        Slash(layout.Backups(AppId.Parse("dictor"))).ShouldBe("/var/lib/atrium/backups/dictor");
        Slash(layout.SttModels).ShouldBe("/var/lib/atrium/stt-models");
        Slash(layout.ProgramRoot("1.2.3")).ShouldBe("/usr/lib/atrium/versions/1.2.3");
        Slash(layout.LockFile).ShouldBe("/run/atrium.lock");
        Slash(layout.BackupLockFile).ShouldBe("/run/atrium-backup.lock");
        Slash(layout.ModelsLockFile).ShouldBe("/run/atrium-models.lock");
    }

    [Test]
    public void A_version_with_path_characters_is_refused()
    {
        Should.Throw<ArgumentException>(() => LinuxAtriumLayout.Production().ProgramRoot("1.0.0/../x"));
    }
}

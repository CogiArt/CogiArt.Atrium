// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Platform.Linux;
using Atrium.Tool.Postgres;
using Shouldly;

namespace Atrium.Tool.Tests.Linux;

[TestFixture]
public class LinuxHbaWriterTests
{
    [Test]
    public void Apps_get_their_own_database_by_peer_and_everything_else_is_rejected()
    {
        var lines = LinuxHbaWriter.Render([new HbaEntry("pennino", "pennino"), new HbaEntry("distill", "distill")], "postgres", "atrium_backup")
            .Split('\n', StringSplitOptions.RemoveEmptyEntries).Skip(1).ToList();

        lines.ShouldBe(
        [
            "local all postgres peer map=atrium",
            "local all atrium_backup peer map=atrium",
            "local pennino pennino peer map=atrium",
            "local distill distill peer map=atrium",
            "local all all reject",
            "host all all 127.0.0.1/32 reject",
            "host all all ::1/128 reject",
        ]);
    }

    [Test]
    public void Postgres_settings_use_the_own_port_and_loopback_only()
    {
        var conf = LinuxPostgresConf.Render(5580);

        conf.ShouldContain("port = 5580");
        conf.ShouldContain("listen_addresses = '127.0.0.1'");
        conf.ShouldNotContain("*");
    }
}

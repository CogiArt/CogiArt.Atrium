// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Platform.Docker;
using Atrium.Tool.Tests.Support;
using Shouldly;

namespace Atrium.Tool.Tests.Docker;

[TestFixture]
[Platform("Linux")]
public class UnixPermissionsTests
{
    [Test]
    public void Owner_is_set_numerically_without_following_links_and_mode_is_applied()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var runner = new FakeProcessRunner();
        var file = Path.GetTempFileName();
        try
        {
            var permissions = new UnixPermissions(runner);

            permissions.SetOwner(file, UnixAccount.Parse("10001:100"));
            permissions.SetMode(file, UnixFileMode.UserRead);

            var call = runner.Calls.ShouldHaveSingleItem();
            call.FileName.ShouldBe("chown");
            call.Arguments.ShouldBe(["-h", "+10001:+100", "--", file]);
            File.GetUnixFileMode(file).ShouldBe(UnixFileMode.UserRead);
        }
        finally
        {
            File.Delete(file);
        }
    }
}

// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Apps;
using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Shouldly;

namespace Atrium.Tool.Tests.Apps;

[TestFixture]
public class AtriumMinVersionTests
{
    [TestCase(null, "0.1.0")]
    [TestCase("0.1.0", "0.1.0")]
    [TestCase("0.1.0", "1.2.3")]
    public void Installed_version_that_is_new_enough_passes(string? minimum, string installed) =>
        Should.NotThrow(() => AtriumMinVersion.Require(minimum, installed));

    [Test]
    public void Older_installed_version_exits_13()
    {
        var failure = Should.Throw<AtriumToolException>(() => AtriumMinVersion.Require("0.2.0", "0.1.9"));

        failure.Code.ShouldBe(AtriumExitCode.AtriumTooOld);
        ((int)AtriumExitCode.AtriumTooOld).ShouldBe(13);
    }

    [TestCase("1.2")]
    [TestCase("a.b.c")]
    [TestCase("1.2.3-beta")]
    public void Malformed_pin_is_a_usage_error(string pin) =>
        Should.Throw<AtriumToolException>(() => AtriumMinVersion.Require(pin, "9.9.9")).Code.ShouldBe(AtriumExitCode.Usage);
}

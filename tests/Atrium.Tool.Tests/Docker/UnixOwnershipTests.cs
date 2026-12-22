// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Cli;
using Atrium.Tool.Platform.Docker;
using Shouldly;

namespace Atrium.Tool.Tests.Docker;

[TestFixture]
public class UnixOwnershipTests
{
    [Test]
    public void Stat_output_gives_owner_and_octal_mode()
    {
        var ownership = UnixOwnership.Parse("10001 0 2750\n");

        ownership.Owner.ShouldBe(new UnixAccount(10001, 0));
        ((int)ownership.Mode).ShouldBe(Convert.ToInt32("2750", 8));
    }

    [TestCase("")]
    [TestCase("1 2")]
    [TestCase("a b 755")]
    [TestCase("0 0 999")]
    public void Anything_else_is_refused(string output)
    {
        Should.Throw<AtriumToolException>(() => UnixOwnership.Parse(output));
    }
}

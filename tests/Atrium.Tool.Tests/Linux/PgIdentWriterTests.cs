// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Platform.Linux;
using Shouldly;

namespace Atrium.Tool.Tests.Linux;

[TestFixture]
public class PgIdentWriterTests
{
    [Test]
    public void Entries_are_rendered_sorted_into_the_atrium_map()
    {
        var text = PgIdentWriter.Render([("root", "atrium_backup"), ("pennino", "pennino"), ("postgres", "postgres")]);

        text.Split('\n', StringSplitOptions.RemoveEmptyEntries).Skip(1).ShouldBe(["atrium pennino pennino", "atrium postgres postgres", "atrium root atrium_backup"]);
    }

    [TestCase("a b", "x")]
    [TestCase("a", "x\ny")]
    [TestCase("A", "x")]
    [TestCase("", "x")]
    public void A_name_that_is_not_plain_is_refused(string osUser, string role)
    {
        Should.Throw<ArgumentException>(() => PgIdentWriter.Render([(osUser, role)]));
    }
}

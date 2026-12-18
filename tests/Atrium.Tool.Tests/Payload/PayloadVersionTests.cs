// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Payload;
using Shouldly;

namespace Atrium.Tool.Tests.Payload;

[TestFixture]
public class PayloadVersionTests
{
    [Test]
    public void Payload_version_compare_newer_equal_older()
    {
        PayloadVersion.Parse("1.0.10").CompareTo(PayloadVersion.Parse("1.0.9")).ShouldBeGreaterThan(0);
        PayloadVersion.Parse("1.0.9").CompareTo(PayloadVersion.Parse("1.0.9")).ShouldBe(0);
        PayloadVersion.Parse("0.9.99").CompareTo(PayloadVersion.Parse("1.0.0")).ShouldBeLessThan(0);
        (PayloadVersion.Parse("2.0.0") > PayloadVersion.Parse("1.99.99")).ShouldBeTrue();
    }

    [TestCase("1.0")]
    [TestCase("1.0.0-beta")]
    [TestCase("v1.0.0")]
    [TestCase("1.0.x")]
    [TestCase("")]
    public void Invalid_version_is_refused(string raw)
    {
        Should.Throw<FormatException>(() => PayloadVersion.Parse(raw));
    }

    [Test]
    public void Round_trips_as_text()
    {
        PayloadVersion.Parse("1.2.3").ToString().ShouldBe("1.2.3");
    }
}

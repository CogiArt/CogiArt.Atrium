// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Platform.Docker;
using Shouldly;

namespace Atrium.Tool.Tests.Docker;

[TestFixture]
public class UnixAccountTests
{
    [TestCase("10001", "10001:10001")]
    [TestCase("10001:100", "10001:100")]
    [TestCase("1654:0", "1654:0")]
    [TestCase("010:011", "10:11")]
    public void Numeric_accounts_are_canonicalised(string text, string expected)
    {
        UnixAccount.Parse(text).ToString().ShouldBe(expected);
    }

    [TestCase("0")]
    [TestCase("0:5")]
    [TestCase("00")]
    [TestCase("")]
    [TestCase("app")]
    [TestCase("app:app")]
    [TestCase("+5")]
    [TestCase("-1")]
    [TestCase(" 5")]
    [TestCase("5 ")]
    [TestCase("5:")]
    [TestCase(":5")]
    [TestCase("5:5:5")]
    [TestCase("4294967295")]
    [TestCase("5:4294967295")]
    [TestCase("99999999999")]
    [TestCase("5\n")]
    public void Anything_else_and_root_are_usage_errors(string text)
    {
        Should.Throw<AtriumToolException>(() => UnixAccount.Parse(text)).Code.ShouldBe(AtriumExitCode.Usage);
    }
}

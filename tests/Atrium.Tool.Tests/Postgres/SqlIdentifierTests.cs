// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Postgres;
using Shouldly;

namespace Atrium.Tool.Tests.Postgres;

[TestFixture]
public class SqlIdentifierTests
{
    [TestCase("pennino", "\"pennino\"")]
    [TestCase("a\"b", "\"a\"\"b\"")]
    public void Identifier_is_quoted_with_doubled_quotes(string raw, string quoted)
    {
        SqlIdentifier.Quoted(raw).ShouldBe(quoted);
    }

    [TestCase("")]
    [TestCase("a\0b")]
    public void Empty_or_nul_is_refused(string raw)
    {
        Should.Throw<ArgumentException>(() => SqlIdentifier.Quoted(raw));
    }
}

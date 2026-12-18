// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Apps;
using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Shouldly;

namespace Atrium.Tool.Tests.Apps;

[TestFixture]
public class AppIdTests
{
    private const string ThirtyOne = "abcdefghijklmnopqrstuvwxyz01234";
    private const string Thirty = "abcdefghijklmnopqrstuvwxyz0123";

    [TestCase("Pennino")]
    [TestCase("a;drop")]
    [TestCase("..\\x")]
    [TestCase("../x")]
    [TestCase("a b")]
    [TestCase("")]
    [TestCase(" ")]
    [TestCase("a")]
    [TestCase("1app")]
    [TestCase("_app")]
    [TestCase("app-x")]
    [TestCase("postgres")]
    [TestCase("public")]
    [TestCase("template0")]
    [TestCase("template1")]
    [TestCase("atrium_backup")]
    [TestCase("atrium_admin")]
    [TestCase("atrium_signin")]
    [TestCase("atriumx")]
    [TestCase("pg_x")]
    [TestCase("app\n")]
    [TestCase("pennіno")]
    [TestCase(ThirtyOne)]
    [TestCase("all")]
    [TestCase("replication")]
    [TestCase("sameuser")]
    [TestCase("samerole")]
    [TestCase("samegroup")]
    [TestCase("none")]
    [TestCase("current_user")]
    [TestCase("session_user")]
    [TestCase("current_role")]
    [TestCase("con")]
    [TestCase("nul")]
    [TestCase("aux")]
    [TestCase("prn")]
    [TestCase("com1")]
    [TestCase("lpt9")]
    [TestCase("pennino_retained_20261218")]
    [TestCase("x_prerestore_1")]
    [TestCase("x_restore")]
    public void Invalid_id_exits_2(string raw)
    {
        Should.Throw<AtriumToolException>(() => AppId.Parse(raw)).Code.ShouldBe(AtriumExitCode.Usage);
        Should.Throw<AtriumToolException>(() => DatabaseName.Parse(raw)).Code.ShouldBe(AtriumExitCode.Usage);
    }

    [Test]
    public void Null_exits_2()
    {
        Should.Throw<AtriumToolException>(() => AppId.Parse(null!)).Code.ShouldBe(AtriumExitCode.Usage);
    }

    [TestCase("pennino")]
    [TestCase("distill")]
    [TestCase("distill_copy")]
    [TestCase("regista")]
    [TestCase(Thirty)]
    public void Valid_id_is_accepted(string raw)
    {
        AppId.Parse(raw).Value.ShouldBe(raw);
        DatabaseName.Parse(raw).Value.ShouldBe(raw);
    }

    [Test]
    public void Longest_database_with_longest_suffix_fits_postgres_identifier_limit()
    {
        var database = DatabaseName.Parse(Thirty);

        database.Retained(new DateOnly(2026, 12, 18)).Length.ShouldBeLessThanOrEqualTo(DatabaseName.PostgresIdentifierMaxBytes);
        database.PreRestore(new DateTime(2026, 12, 18, 23, 59, 59, DateTimeKind.Utc)).Length
            .ShouldBeLessThanOrEqualTo(DatabaseName.PostgresIdentifierMaxBytes);
    }

    [Test]
    public void Suffixed_names_follow_the_spec()
    {
        var database = DatabaseName.Parse("distill");

        database.Retained(new DateOnly(2026, 12, 18)).ShouldBe("distill_retained_20261218");
        database.PreRestore(new DateTime(2026, 12, 18, 14, 2, 10, DateTimeKind.Utc)).ShouldBe("distill_prerestore_20261218140210");
    }

    [Test]
    public void Default_app_id_is_empty_and_refused_as_value()
    {
        Should.Throw<InvalidOperationException>(() => default(AppId).Value);
    }
}

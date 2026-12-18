// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Postgres;
using Npgsql;
using Shouldly;

namespace Atrium.Tool.Tests.Postgres;

[TestFixture]
public class NpgsqlPostgresAdminTests
{
    [Test]
    public void Superuser_connection_requires_scram_on_loopback_without_pooling()
    {
        var builder = new NpgsqlConnectionStringBuilder(NpgsqlPostgresAdmin.ConnectionString(5580, "secret", "postgres"));

        builder.RequireAuth.ShouldBe("ScramSHA256");
        builder.Host.ShouldBe("127.0.0.1");
        builder.Port.ShouldBe(5580);
        builder.Pooling.ShouldBeFalse();
        builder.Username.ShouldBe("atrium_admin");
    }
}

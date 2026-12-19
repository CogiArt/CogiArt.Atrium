// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Postgres;
using Atrium.Tool.Tests.Support;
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

    [Test]
    public async Task Trusting_server_is_accepted_by_a_client_without_require_auth()
    {
        await using var server = new TrustingPostgresServer();
        var builder = new NpgsqlConnectionStringBuilder(NpgsqlPostgresAdmin.ConnectionString(server.Port, "secret", "postgres"))
        {
            RequireAuth = null,
        };
        await using var connection = WithoutTypeLoading(builder.ConnectionString).CreateConnection();

        await connection.OpenAsync();

        connection.State.ShouldBe(System.Data.ConnectionState.Open);
    }

    [Test]
    public async Task Superuser_connection_refuses_a_server_that_skips_authentication()
    {
        await using var server = new TrustingPostgresServer();
        await using var connection = WithoutTypeLoading(NpgsqlPostgresAdmin.ConnectionString(server.Port, "secret", "postgres")).CreateConnection();

        var failure = await Should.ThrowAsync<NpgsqlException>(() => connection.OpenAsync());

        failure.Message.ShouldContain("authentication", Case.Insensitive);
    }

    private static NpgsqlDataSource WithoutTypeLoading(string connectionString)
    {
        var builder = new NpgsqlDataSourceBuilder(connectionString);
        builder.ConfigureTypeLoading(typeLoading => typeLoading.EnableTypeLoading(false));
        return builder.Build();
    }
}

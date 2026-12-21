// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Postgres;
using Npgsql;

namespace Atrium.Tool.Platform.Docker;

/// <summary>
/// Administrator connection to the PostgreSQL container over the compose network: role <c>postgres</c> with the password of the
/// <c>atrium-admin</c> secret, SCRAM only.
/// </summary>
/// <param name="host">Service name of the PostgreSQL container.</param>
/// <param name="port">PostgreSQL port inside the compose network.</param>
/// <param name="password">Superuser password (already registered with the redactor).</param>
/// <param name="database">Database to connect to; the maintenance database postgres by default.</param>
public sealed class TcpPostgresAdmin(string host, int port, string password, string database = NpgsqlPostgresAdmin.MaintenanceDatabase) : IPostgresAdmin
{
    private const string ApplicationName = "atrium";
    private const int ConnectTimeoutSeconds = 5;
    private const string ScramOnly = "ScramSHA256";

    private readonly ConnectionStringPostgresAdmin _inner = new(ConnectionString(host, port, password, database));

    public Task ExecuteAsync(string sql, CancellationToken cancellationToken) => _inner.ExecuteAsync(sql, cancellationToken);

    public Task<object?> ScalarAsync(string sql, CancellationToken cancellationToken) => _inner.ScalarAsync(sql, cancellationToken);

    public Task<IReadOnlyList<string>> FirstColumnAsync(string sql, CancellationToken cancellationToken) => _inner.FirstColumnAsync(sql, cancellationToken);

    public static string ConnectionString(string host, int port, string password, string database) =>
        new NpgsqlConnectionStringBuilder
        {
            Host = host,
            Port = port,
            Username = DockerSettings.DefaultPostgresRole,
            Password = password,
            Database = database,
            ApplicationName = ApplicationName,
            Timeout = ConnectTimeoutSeconds,
            Pooling = false,
            RequireAuth = ScramOnly,
        }.ConnectionString;
}

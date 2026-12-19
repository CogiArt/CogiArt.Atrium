// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Postgres;
using Npgsql;

namespace Atrium.Tool.Platform.Linux;

/// <summary>
/// Administrator connection to the Atrium cluster on Linux: the local socket as role <c>postgres</c>, no password. The server accepts it
/// only through peer authentication and the map (root, and the operating-system user postgres, may act as postgres).
/// </summary>
/// <param name="port">Port of the Atrium cluster (names the socket file).</param>
/// <param name="database">Database to connect to; the maintenance database postgres by default.</param>
public sealed class SocketPostgresAdmin(int port, string database = NpgsqlPostgresAdmin.MaintenanceDatabase) : IPostgresAdmin
{
    private const string ApplicationName = "atrium";
    private const int ConnectTimeoutSeconds = 5;
    private const string Role = "postgres";

    private readonly ConnectionStringPostgresAdmin _inner = new(ConnectionString(port, database));

    public Task ExecuteAsync(string sql, CancellationToken cancellationToken) => _inner.ExecuteAsync(sql, cancellationToken);

    public Task<object?> ScalarAsync(string sql, CancellationToken cancellationToken) => _inner.ScalarAsync(sql, cancellationToken);

    public Task<IReadOnlyList<string>> FirstColumnAsync(string sql, CancellationToken cancellationToken) => _inner.FirstColumnAsync(sql, cancellationToken);

    public static string ConnectionString(int port, string database) =>
        new NpgsqlConnectionStringBuilder
        {
            Host = LinuxPostgresConf.SocketFolder,
            Port = port,
            Username = Role,
            Database = database,
            ApplicationName = ApplicationName,
            Timeout = ConnectTimeoutSeconds,
            Pooling = false,
        }.ConnectionString;
}

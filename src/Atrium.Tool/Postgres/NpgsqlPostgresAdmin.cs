// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Constants;
using Npgsql;

namespace Atrium.Tool.Postgres;

/// <summary>
/// Runs administrative SQL as the superuser atrium_admin over loopback. The password comes from the admin folder and is never part
/// of a logged string; callers build SQL from validated identifiers only (quoted with <see cref="SqlIdentifier"/>).
/// </summary>
/// <param name="port">Port of the Atrium cluster.</param>
/// <param name="password">Superuser password (already registered with the redactor).</param>
/// <param name="database">Database to connect to; the maintenance database postgres by default.</param>
public sealed class NpgsqlPostgresAdmin(int port, string password, string database = NpgsqlPostgresAdmin.MaintenanceDatabase) : IPostgresAdmin
{
    public const string MaintenanceDatabase = "postgres";
    private const string ApplicationName = "atrium";
    private const int ConnectTimeoutSeconds = 5;

    public async Task ExecuteAsync(string sql, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<object?> ScalarAsync(string sql, CancellationToken cancellationToken)
    {
        await using var connection = await OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = new NpgsqlCommand(sql, connection);
        return await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
    }

    private async Task<NpgsqlConnection> OpenAsync(CancellationToken cancellationToken)
    {
        var builder = new NpgsqlConnectionStringBuilder
        {
            Host = AtriumDefaults.LoopbackAddress,
            Port = port,
            Username = AtriumNames.AdminRole,
            Password = password,
            Database = database,
            ApplicationName = ApplicationName,
            Timeout = ConnectTimeoutSeconds,
            Pooling = false,
        };
        var connection = new NpgsqlConnection(builder.ConnectionString);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        return connection;
    }
}

// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Constants;
using Npgsql;

namespace Atrium.Tool.Postgres;

/// <summary>
/// Runs administrative SQL as the superuser atrium_admin over loopback. The password comes from the admin folder and is never part
/// of a logged string; callers build SQL from validated identifiers only (quoted with <see cref="SqlIdentifier"/>). Only SCRAM is
/// accepted, so a foreign listener on the port can never obtain the password.
/// </summary>
/// <param name="port">Port of the Atrium cluster.</param>
/// <param name="password">Superuser password (already registered with the redactor).</param>
/// <param name="database">Database to connect to; the maintenance database postgres by default.</param>
public sealed class NpgsqlPostgresAdmin(int port, string password, string database = NpgsqlPostgresAdmin.MaintenanceDatabase) : IPostgresAdmin
{
    public const string MaintenanceDatabase = "postgres";
    private const string ApplicationName = "atrium";
    private const int ConnectTimeoutSeconds = 5;
    private const string ScramOnly = "ScramSHA256";

    private readonly ConnectionStringPostgresAdmin _inner = new(ConnectionString(port, password, database));

    public Task ExecuteAsync(string sql, CancellationToken cancellationToken) => _inner.ExecuteAsync(sql, cancellationToken);

    public Task<object?> ScalarAsync(string sql, CancellationToken cancellationToken) => _inner.ScalarAsync(sql, cancellationToken);

    public Task<IReadOnlyList<string>> FirstColumnAsync(string sql, CancellationToken cancellationToken) => _inner.FirstColumnAsync(sql, cancellationToken);

    public static string ConnectionString(int port, string password, string database) =>
        new NpgsqlConnectionStringBuilder
        {
            Host = AtriumDefaults.LoopbackAddress,
            Port = port,
            Username = AtriumNames.AdminRole,
            Password = password,
            Database = database,
            ApplicationName = ApplicationName,
            Timeout = ConnectTimeoutSeconds,
            Pooling = false,
            RequireAuth = ScramOnly,
        }.ConnectionString;
}

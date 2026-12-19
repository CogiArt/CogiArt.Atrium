// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Text.Json;
using Atrium.Tool.Constants;
using Atrium.Tool.Logging;
using Atrium.Tool.Paths;
using Atrium.Tool.Registry;
using Atrium.Tool.Secrets;
using Npgsql;

namespace Atrium.Tool.Backup;

/// <summary>
/// Takes the snapshot with the role atrium_backup: a REPEATABLE READ transaction exports its snapshot, the row counts and the
/// large-object count are read inside it, and pg_dump (custom format) imports the same snapshot while the transaction stays open, so
/// counts and dump agree even while the app keeps writing. The password goes to pg_dump through PGPASSWORD, never an argument. The
/// dump is only valid when pg_dump exited with 0; any other outcome throws before a file is published.
/// </summary>
/// <param name="layout">Folders of this installation (the backup password lives in admin).</param>
/// <param name="tools">Runs pg_dump.</param>
/// <param name="redactor">Learns the backup password so no log line can carry it.</param>
public sealed class PgDumpSnapshot(AtriumLayout layout, ToolProcess tools, SecretRedactor redactor, PgConnectionStyle? style = null) : IDatabaseSnapshot
{
    private const string ApplicationName = "atrium-backup";
    private const string ScramOnly = "ScramSHA256";
    private const int VersionParts = 2;
    private const string PasswordVariable = "PGPASSWORD";

    public async Task<SnapshotResult> TakeAsync(AppEntry app, PostgresSection postgres, string dumpPath, CancellationToken cancellationToken)
    {
        var connectionStyle = style ?? PgConnectionStyle.Windows;
        var password = connectionStyle.UsesPassword ? SecretFile.Read(Path.Combine(layout.Admin, AtriumPaths.PgBackupFile)) : null;
        if (password is not null)
        {
            redactor.Register(password);
        }

        var binDir = postgres.BinDir ?? throw new InvalidOperationException("The registry has no PostgreSQL tool folder.");
        var dump = Path.Combine(binDir, connectionStyle.DumpExecutable);
        await using var connection = new NpgsqlConnection(new NpgsqlConnectionStringBuilder
        {
            Host = connectionStyle.Host,
            Port = postgres.Port,
            Username = AtriumNames.BackupRole,
            Password = password,
            Database = app.Database,
            ApplicationName = ApplicationName,
            Timeout = AtriumDefaults.SnapshotConnectSeconds,
            Pooling = false,
            RequireAuth = connectionStyle.UsesPassword ? ScramOnly : null,
        }.ConnectionString);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await Execute(connection, SnapshotSql.Begin, cancellationToken).ConfigureAwait(false);
        await Execute(connection, SnapshotSql.SafeSearchPath, cancellationToken).ConfigureAwait(false);
        var snapshot = (string)(await Scalar(connection, SnapshotSql.ExportSnapshot, cancellationToken).ConfigureAwait(false))!;
        var version = (string)(await Scalar(connection, SnapshotSql.ServerVersion, cancellationToken).ConfigureAwait(false))!;
        var counts = await CountsAsync(connection, cancellationToken).ConfigureAwait(false);
        var toolVersion = await tools.RunAsync(dump, ["--version"], new Dictionary<string, string>(), TimeSpan.FromSeconds(AtriumDefaults.ToolVersionTimeoutSeconds), cancellationToken).ConfigureAwait(false);
        await tools.RunAsync(
            dump,
            [
                "--format=custom", "--no-password", $"--snapshot={snapshot}", $"--host={connectionStyle.Host}", $"--port={postgres.Port}",
                $"--username={AtriumNames.BackupRole}", $"--dbname={app.Database}", $"--file={dumpPath}",
            ],
            password is null ? new Dictionary<string, string>() : new Dictionary<string, string> { [PasswordVariable] = password },
            TimeSpan.FromHours(AtriumDefaults.DumpTimeoutHours),
            cancellationToken).ConfigureAwait(false);
        return new SnapshotResult(MajorMinor(version), MajorMinor(toolVersion.Output), JsonSerializer.SerializeToUtf8Bytes(counts));
    }

    private static async Task<object> CountsAsync(NpgsqlConnection connection, CancellationToken cancellationToken)
    {
        var rows = new SortedDictionary<string, long>(StringComparer.Ordinal);
        var tables = new List<string>();
        await using (var command = new NpgsqlCommand(SnapshotSql.Tables, connection))
        await using (var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false))
        {
            while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                tables.Add(reader.GetString(0));
            }
        }

        foreach (var table in tables)
        {
            rows[table] = (long)(await Scalar(connection, SnapshotSql.CountOf(table), cancellationToken).ConfigureAwait(false))!;
        }

        var largeObjects = (long)(await Scalar(connection, SnapshotSql.LargeObjects, cancellationToken).ConfigureAwait(false))!;
        return new { rows, largeObjects };
    }

    private static async Task Execute(NpgsqlConnection connection, string sql, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task<object?> Scalar(NpgsqlConnection connection, string sql, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        return await command.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false);
    }

    private static string MajorMinor(string text)
    {
        var token = text.Split([' ', '\r', '\n', '(', ')'], StringSplitOptions.RemoveEmptyEntries).LastOrDefault(part => char.IsAsciiDigit(part[0])) ?? string.Empty;
        var numbers = token.Split('.').TakeWhile(part => part.All(char.IsAsciiDigit)).Take(VersionParts);
        return string.Join('.', numbers);
    }
}

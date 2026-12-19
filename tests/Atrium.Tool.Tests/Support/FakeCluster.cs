// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Text.RegularExpressions;

namespace Atrium.Tool.Tests.Support;

/// <summary>
/// Databases, owners and roles of a pretend cluster, changed by the statements Atrium runs, so a register, unregister and re-register
/// sequence can be followed without PostgreSQL.
/// </summary>
public sealed partial class FakeCluster
{
    public Dictionary<string, string> Databases { get; } = new(StringComparer.Ordinal);

    public Dictionary<string, bool> Roles { get; } = new(StringComparer.Ordinal);

    public Func<string, bool> Fail { get; set; } = _ => false;

    public void Execute(string sql)
    {
        if (Fail(sql))
        {
            throw new InvalidOperationException("connection lost");
        }

        var names = Quoted().Matches(sql).Select(match => match.Groups[1].Value).ToList();
        if (sql.StartsWith("CREATE ROLE", StringComparison.Ordinal))
        {
            Roles[names[0]] = true;
        }
        else if (sql.StartsWith("ALTER ROLE", StringComparison.Ordinal) && sql.Contains(" NOLOGIN", StringComparison.Ordinal))
        {
            Roles[names[0]] = false;
        }
        else if (sql.StartsWith("ALTER ROLE", StringComparison.Ordinal) && sql.Contains(" LOGIN", StringComparison.Ordinal))
        {
            Roles[names[0]] = true;
        }
        else if (sql.StartsWith("DROP ROLE", StringComparison.Ordinal))
        {
            Roles.Remove(names[0]);
        }
        else if (sql.StartsWith("CREATE DATABASE", StringComparison.Ordinal))
        {
            Databases[names[0]] = names[1];
        }
        else if (sql.StartsWith("DROP DATABASE", StringComparison.Ordinal))
        {
            Databases.Remove(names[0]);
        }
        else if (sql.StartsWith("ALTER DATABASE", StringComparison.Ordinal) && sql.Contains(" RENAME TO ", StringComparison.Ordinal))
        {
            Databases[names[1]] = Databases[names[0]];
            Databases.Remove(names[0]);
        }
    }

    public object? Answer(string sql)
    {
        var literal = Literal().Match(sql) is { Success: true } match ? match.Groups[1].Value : null;
        if (sql.Contains("pg_auth_members", StringComparison.Ordinal) || sql.Contains("pg_hba_file_rules", StringComparison.Ordinal)
            || sql.Contains("pg_terminate_backend", StringComparison.Ordinal))
        {
            return 0L;
        }

        if (sql.Contains("pg_roles", StringComparison.Ordinal))
        {
            return literal is not null && Roles.ContainsKey(literal) ? 1L : 0L;
        }

        if (sql.Contains("pg_database", StringComparison.Ordinal))
        {
            return literal is not null && Databases.TryGetValue(literal, out var owner) ? owner : null;
        }

        return sql.Contains("pg_reload_conf", StringComparison.Ordinal) ? true : null;
    }

    [GeneratedRegex("\"([^\"]+)\"")]
    private static partial Regex Quoted();

    [GeneratedRegex("'([^']+)'")]
    private static partial Regex Literal();
}

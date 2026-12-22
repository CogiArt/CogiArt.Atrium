// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Text.RegularExpressions;
using Atrium.Tool.Tests.Ensure;

namespace Atrium.Tool.Tests.Docker;

/// <summary>
/// Roles and databases of a fake PostgreSQL server: answers the tool's catalogue queries and applies the statements that create or
/// rename them.
/// </summary>
internal sealed class FakeDockerDatabases
{
    public FakeDockerDatabases()
    {
        Admin = new FakePostgresAdmin { Answer = Answer, OnExecute = Apply, Column = Column };
    }

    public FakePostgresAdmin Admin { get; }

    public Dictionary<string, string> Databases { get; } = [];

    public HashSet<string> Roles { get; } = [];

    public int Memberships { get; set; }

    private object? Answer(string sql)
    {
        var name = Regex.Match(sql, "'([a-z0-9_]+)'").Groups[1].Value;
        if (sql.Contains("pg_get_userbyid", StringComparison.Ordinal))
        {
            return Databases.GetValueOrDefault(name);
        }

        if (sql.Contains("pg_auth_members", StringComparison.Ordinal))
        {
            return (long)Memberships;
        }

        return sql.Contains("pg_roles", StringComparison.Ordinal) ? (Roles.Contains(name) ? 1L : 0L) : 1;
    }

    private IReadOnlyList<string> Column(string sql)
    {
        var prefix = Regex.Match(sql, "'([a-z0-9_]+_retained_)'").Groups[1].Value;
        var owner = Regex.Match(sql, "pg_get_userbyid\\(datdba\\) = '([a-z0-9_]+)'").Groups[1].Value;
        return prefix.Length == 0 ? [] : [.. Databases.Where(entry => entry.Value == owner && entry.Key.StartsWith(prefix, StringComparison.Ordinal)).Select(entry => entry.Key)];
    }

    private void Apply(string sql)
    {
        var role = Regex.Match(sql, "^CREATE ROLE \"([a-z0-9_]+)\"");
        if (role.Success)
        {
            Roles.Add(role.Groups[1].Value);
        }

        var database = Regex.Match(sql, "^CREATE DATABASE \"([a-z0-9_]+)\" OWNER \"([a-z0-9_]+)\"");
        if (database.Success)
        {
            Databases[database.Groups[1].Value] = database.Groups[2].Value;
        }

        var rename = Regex.Match(sql, "^ALTER DATABASE \"([a-z0-9_]+)\" RENAME TO \"([a-z0-9_]+)\"");
        if (rename.Success && Databases.Remove(rename.Groups[1].Value, out var owner))
        {
            Databases[rename.Groups[2].Value] = owner;
        }
    }
}

// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Text.RegularExpressions;

namespace Atrium.Tool.Postgres;

/// <summary>
/// One pg_hba.conf rule for one database and one role; names are plain lower case identifiers and never an hba keyword (all,
/// sameuser, samerole, samegroup, replication), a group (+) or a file reference (@).
/// </summary>
public sealed partial record HbaEntry
{
    private static readonly string[] Keywords = ["all", "sameuser", "samerole", "samegroup", "replication"];

    public HbaEntry(string database, string role)
    {
        Database = Checked(database, nameof(database));
        Role = Checked(role, nameof(role));
    }

    public string Database { get; }

    public string Role { get; }

    private static string Checked(string name, string parameter) =>
        Name().IsMatch(name) && !Keywords.Contains(name, StringComparer.Ordinal)
            ? name
            : throw new ArgumentException($"'{name}' cannot appear in pg_hba.conf.", parameter);

    [GeneratedRegex(@"^[a-z][a-z0-9_]{0,62}\z", RegexOptions.CultureInvariant)]
    private static partial Regex Name();
}

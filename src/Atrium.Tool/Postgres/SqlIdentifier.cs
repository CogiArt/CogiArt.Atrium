// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

namespace Atrium.Tool.Postgres;

/// <summary>
/// Quotes an SQL identifier for PostgreSQL (double quotes, embedded quotes doubled). Used only on names that already passed the
/// identifier rule; quoting is the second line of defence, never the first.
/// </summary>
public static class SqlIdentifier
{
    private const string Quote = "\"";
    private const string DoubledQuote = "\"\"";

    public static string Quoted(string identifier)
    {
        if (string.IsNullOrEmpty(identifier) || identifier.Contains('\0', StringComparison.Ordinal))
        {
            throw new ArgumentException("An SQL identifier must be a non-empty string without NUL.", nameof(identifier));
        }

        return Quote + identifier.Replace(Quote, DoubledQuote, StringComparison.Ordinal) + Quote;
    }
}

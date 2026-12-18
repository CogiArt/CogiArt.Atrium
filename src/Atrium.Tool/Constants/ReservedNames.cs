// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

namespace Atrium.Tool.Constants;

/// <summary>
/// Database and role names an app may never take: Atrium's own roles, the reserved sign-in slot and PostgreSQL's built-in names,
/// plus the prefixes reserved for PostgreSQL and Atrium.
/// </summary>
public static class ReservedNames
{
    private const string Postgres = "postgres";
    private const string Public = "public";
    private const string Template0 = "template0";
    private const string Template1 = "template1";
    private const string PostgresPrefix = "pg_";
    private const string AtriumPrefix = "atrium";

    public static readonly IReadOnlySet<string> Identifiers = new HashSet<string>(StringComparer.Ordinal)
    {
        AtriumNames.SignInIdentifier,
        AtriumNames.AdminRole,
        AtriumNames.BackupRole,
        Postgres,
        Public,
        Template0,
        Template1,
    };

    public static readonly IReadOnlyList<string> IdentifierPrefixes = [PostgresPrefix, AtriumPrefix];
}

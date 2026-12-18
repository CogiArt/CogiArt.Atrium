// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

namespace Atrium.Tool.Constants;

/// <summary>
/// Database and role names an app may never take: Atrium's own roles, the reserved sign-in slot, PostgreSQL's built-in names and
/// reserved role names, pg_hba.conf keywords and Windows device names (an id also becomes a folder and file name), plus the prefixes
/// reserved for PostgreSQL and Atrium and the infixes and suffixes of names Atrium derives (retained, pre-restore, restore copies).
/// </summary>
public static class ReservedNames
{
    private const string Postgres = "postgres";
    private const string Public = "public";
    private const string Template0 = "template0";
    private const string Template1 = "template1";
    private const string PostgresPrefix = "pg_";
    private const string AtriumPrefix = "atrium";
    private const string RetainedInfix = "_retained_";
    private const string PreRestoreInfix = "_prerestore_";
    private const string RestoreSuffix = "_restore";

    public static readonly IReadOnlySet<string> Identifiers = new HashSet<string>(StringComparer.Ordinal)
    {
        AtriumNames.SignInIdentifier,
        AtriumNames.AdminRole,
        AtriumNames.BackupRole,
        Postgres,
        Public,
        Template0,
        Template1,
        "all",
        "replication",
        "sameuser",
        "samerole",
        "samegroup",
        "none",
        "current_user",
        "session_user",
        "current_role",
        "con",
        "nul",
        "aux",
        "prn",
        "com1",
        "com2",
        "com3",
        "com4",
        "com5",
        "com6",
        "com7",
        "com8",
        "com9",
        "lpt1",
        "lpt2",
        "lpt3",
        "lpt4",
        "lpt5",
        "lpt6",
        "lpt7",
        "lpt8",
        "lpt9",
    };

    public static readonly IReadOnlyList<string> IdentifierPrefixes = [PostgresPrefix, AtriumPrefix];

    public static readonly IReadOnlyList<string> IdentifierInfixes = [RetainedInfix, PreRestoreInfix];

    public static readonly IReadOnlyList<string> IdentifierSuffixes = [RestoreSuffix];
}

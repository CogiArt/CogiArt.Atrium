// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

namespace Atrium.Tool.Backup;

/// <summary>
/// SQL of the snapshot transaction. Table names come back from the server already quoted with format('%I.%I'), so no identifier is
/// ever built by this tool. Only ordinary tables are counted and with ONLY, so a partitioned or inherited table is not counted twice
/// (its partitions are ordinary tables of their own).
/// </summary>
public static class SnapshotSql
{
    public const string Begin = "BEGIN ISOLATION LEVEL REPEATABLE READ READ ONLY";

    public const string SafeSearchPath = "SET LOCAL search_path = pg_catalog";

    public const string ExportSnapshot = "SELECT pg_export_snapshot()";

    public const string ServerVersion = "SHOW server_version";

    public const string LargeObjects = "SELECT count(*) FROM pg_catalog.pg_largeobject_metadata";

    public const string Tables =
        "SELECT format('%I.%I', n.nspname, c.relname) FROM pg_catalog.pg_class c JOIN pg_catalog.pg_namespace n ON n.oid = c.relnamespace "
        + "WHERE c.relkind = 'r' AND n.nspname <> 'information_schema' AND n.nspname NOT LIKE 'pg\\_%' ORDER BY 1";

    public static string CountOf(string quotedTable) => $"SELECT count(*) FROM ONLY {quotedTable}";
}

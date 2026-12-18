// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

namespace Atrium.Tool.Registry;

/// <summary>
/// PostgreSQL part of the registry: the running major, its port (recorded once, never re-searched), folders and upgrade state.
/// </summary>
/// <param name="Port">Port recorded at the first ensure.</param>
/// <param name="DataDir">Cluster folder holding the Atrium marker.</param>
/// <param name="BinDir">Folder of the server's client tools (pg_dump, pg_restore, psql) for the apps.</param>
/// <param name="FallbackClusters">Old clusters kept after a major upgrade until the owner drops them.</param>
/// <param name="PendingMajor">A postponed major switch and the apps still below its minimum version.</param>
public sealed record PostgresSection(
    int Major,
    string Version,
    int Port,
    string DataDir,
    IReadOnlyList<FallbackCluster> FallbackClusters,
    string? BinDir = null,
    PendingMajor? PendingMajor = null);

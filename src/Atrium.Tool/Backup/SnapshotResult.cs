// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

namespace Atrium.Tool.Backup;

/// <summary>
/// What a snapshot reports besides the dump file.
/// </summary>
/// <param name="PostgresVersion">Server version as major.minor.</param>
/// <param name="DumpToolVersion">pg_dump version as major.minor.</param>
/// <param name="CountsJson">UTF-8 JSON of the row counts per table and the large-object count.</param>
public sealed record SnapshotResult(string PostgresVersion, string DumpToolVersion, byte[] CountsJson);

// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Registry;

namespace Atrium.Tool.Backup;

/// <summary>
/// Takes one consistent snapshot of an app's database: the plain dump written to <c>dumpPath</c>, and the row counts and large-object
/// count taken in the same snapshot as JSON.
/// </summary>
public interface IDatabaseSnapshot
{
    Task<SnapshotResult> TakeAsync(AppEntry app, PostgresSection postgres, string dumpPath, CancellationToken cancellationToken);
}

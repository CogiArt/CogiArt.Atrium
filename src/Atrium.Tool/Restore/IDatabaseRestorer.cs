// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Registry;

namespace Atrium.Tool.Restore;

/// <summary>
/// Loads a plain dump file into an empty database as the temporary restore role, acting as the app's role (so nothing in an untrusted
/// dump runs with more rights than the app has).
/// </summary>
public interface IDatabaseRestorer
{
    Task RestoreAsync(PostgresSection postgres, string database, string appRole, string restorePassword, string dumpPath, CancellationToken cancellationToken);
}

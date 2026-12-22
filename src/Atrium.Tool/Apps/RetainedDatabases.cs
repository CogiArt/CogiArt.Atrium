// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Postgres;
using Atrium.Tool.Registry;
using Microsoft.Extensions.Logging;

namespace Atrium.Tool.Apps;

/// <summary>
/// Gives a re-registered app its kept data back: the newest retained database of the app is renamed to the live name, or nothing when
/// a crash already left it there. Refused before any change when the entry, the owners or the existing databases do not fit.
/// </summary>
public static class RetainedDatabases
{
    /// <returns>The retained entry the caller has to drop from the registry; null when the app has none.</returns>
    public static async Task<RetainedEntry?> ReattachAsync(
        IPostgresAdmin admin, AtriumRegistry registry, AppId app, DatabaseName database, ILogger logger, CancellationToken cancellationToken)
    {
        var retained = registry.Retained
            .Where(entry => string.Equals(entry.App, app.Value, StringComparison.Ordinal))
            .MaxBy(entry => entry.Since);
        if (retained is null)
        {
            return null;
        }

        var retainedOwner = await admin.ScalarAsync(AppSqlBuilder.DatabaseOwner(retained.Database), cancellationToken).ConfigureAwait(false) as string;
        var targetOwner = await admin.ScalarAsync(AppSqlBuilder.DatabaseOwner(database.Value), cancellationToken).ConfigureAwait(false) as string;
        var problem = !string.Equals(retained.Role, app.Value, StringComparison.Ordinal) ? $"the retained entry names the role '{retained.Role}'"
            : retainedOwner is not null && !string.Equals(retainedOwner, app.Value, StringComparison.Ordinal) ? $"'{retained.Database}' belongs to '{retainedOwner}'"
            : retainedOwner is not null && targetOwner is not null ? $"both '{database.Value}' and the retained '{retained.Database}' exist"
            : retainedOwner is null && !string.Equals(targetOwner, app.Value, StringComparison.Ordinal) ? $"neither the retained '{retained.Database}' nor '{database.Value}' of this app exists"
            : null;
        if (problem is not null)
        {
            throw new AtriumToolException(AtriumExitCode.Error, $"Cannot re-attach '{app.Value}': {problem}. Nothing was changed.");
        }

        if (retainedOwner is not null)
        {
            await admin.ExecuteAsync(AppSqlBuilder.RenameDatabase(retained.Database, database.Value), cancellationToken).ConfigureAwait(false);
            logger.LogInformation("Re-attached the retained database {Retained} as {Database}.", retained.Database, database.Value);
        }

        return retained;
    }
}

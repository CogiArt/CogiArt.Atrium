// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Data.Common;
using Atrium.Tool.Cli;
using Atrium.Tool.Constants;

namespace Atrium.Tool.Postgres;

/// <summary>
/// Waits until PostgreSQL answers SELECT 1, probing at an interval; not answering within the timeout is exit 8 (unhealthy).
/// </summary>
public static class PostgresHealth
{
    private const string Probe = "SELECT 1";

    public static async Task WaitUntilHealthyAsync(IPostgresAdmin admin, TimeSpan timeout, TimeSpan interval, CancellationToken cancellationToken)
    {
        var deadline = DateTime.UtcNow + timeout;
        Exception? last = null;
        while (DateTime.UtcNow < deadline)
        {
            try
            {
                await admin.ScalarAsync(Probe, cancellationToken).ConfigureAwait(false);
                return;
            }
            catch (Exception failure) when (failure is DbException or InvalidOperationException or TimeoutException or IOException)
            {
                last = failure;
            }

            await Task.Delay(interval, cancellationToken).ConfigureAwait(false);
        }

        throw new AtriumToolException(AtriumExitCode.Unhealthy, $"PostgreSQL did not answer within {timeout}: {last?.Message}");
    }
}

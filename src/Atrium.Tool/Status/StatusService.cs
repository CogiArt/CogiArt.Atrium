// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Registry;

namespace Atrium.Tool.Status;

/// <summary>
/// Builds the status from atrium.json and a credential-free health probe of PostgreSQL, so it works for any user and while the cluster
/// is stopped. The nightly run is stale when its last success is older than 26 hours, or, when it never ran, once an app has been
/// registered for longer than that.
/// </summary>
/// <param name="store">Registry file.</param>
/// <param name="postgresAnswers">Tells whether PostgreSQL answers on a loopback port.</param>
/// <param name="time">Source of now.</param>
/// <param name="speechAnswers">Tells whether the speech service answers its health route on a loopback port; null counts as not answering.</param>
/// <param name="installedModels">Ids of the models whose folder exists; null means none.</param>
public sealed class StatusService(
    IRegistryStore store,
    Func<int, bool> postgresAnswers,
    TimeProvider time,
    Func<int, bool>? speechAnswers = null,
    Func<IReadOnlyList<string>>? installedModels = null)
{
    private static readonly TimeSpan StaleAfter = TimeSpan.FromHours(AtriumDefaults.NightlyStaleHours);

    public StatusReport Report(bool publicOnly)
    {
        var registry = store.Read();
        if (registry is null || registry.Removed)
        {
            throw new AtriumToolException(AtriumExitCode.Error, "Atrium is not installed on this computer.");
        }

        var now = time.GetUtcNow();
        var lastNightly = registry.Backup.LastNightlySuccess;
        var stale = lastNightly is { } last
            ? now - last > StaleAfter
            : registry.Apps.Any(app => now - app.RegisteredAt > StaleAfter);
        var postgres = new PostgresStatus(
            postgresAnswers(registry.Postgres.Port) ? ServiceState.Healthy : ServiceState.Unhealthy,
            registry.Postgres.Port,
            registry.Postgres.Major,
            registry.Postgres.PendingMajor?.Major);
        return new StatusReport(
            registry.AtriumVersion,
            postgres,
            registry.Stt is { } stt
                ? new SttStatus(speechAnswers?.Invoke(stt.Port) == true ? ServiceState.Healthy : ServiceState.Unhealthy, stt.Port, stt.Version, installedModels?.Invoke() ?? [])
                : null,
            [.. registry.Apps.Select(app => new AppStatus(app.Id, app.Database, null, BackupState.None))],
            new NightlyStatus(lastNightly, stale),
            registry.Backup.RecoveryKey.State,
            publicOnly ? null : registry.InstallId,
            publicOnly ? null : registry.Postgres.DataDir,
            new SecondTargetStatus(
                registry.Backup.SecondTargetDir is not null,
                registry.Backup.LastSecondCopy,
                registry.Backup.SecondTargetDir is not null && (registry.Backup.LastSecondCopy is not { } copy || now - copy > StaleAfter)));
    }

    public static AtriumExitCode ExitCodeOf(StatusReport report)
    {
        if (report.Postgres.State != ServiceState.Healthy || report.Stt?.State == ServiceState.Unhealthy)
        {
            return AtriumExitCode.Unhealthy;
        }

        return report.RecoveryKeyState == RecoveryKeyState.Missing ? AtriumExitCode.RecoveryKeyMissing : AtriumExitCode.Ok;
    }
}

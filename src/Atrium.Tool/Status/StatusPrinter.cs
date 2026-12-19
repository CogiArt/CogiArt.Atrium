// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Globalization;
using System.Text;
using System.Text.Json;
using Atrium.Tool.Registry;

namespace Atrium.Tool.Status;

/// <summary>
/// Writes a status report as compact JSON (for setups and apps) or as a short table for people.
/// </summary>
public static class StatusPrinter
{
    private const string Never = "never";
    private const string None = "none";
    private const string MissingMark = " (no recovery key yet: a backup cannot be restored on another computer; run atrium rotate-recovery-key)";
    private const string NoSecondTarget = "none (backups only on this disk; set one with atrium backup-target --set <folder>)";
    private const string StaleMark = " (stale)";
    private const string TimeFormat = "yyyy-MM-dd HH:mm 'UTC'";

    public static string Json(StatusReport report) => JsonSerializer.Serialize(report, StatusJson.Default.StatusReport);

    public static string Table(StatusReport report)
    {
        var text = new StringBuilder();
        var culture = CultureInfo.InvariantCulture;
        text.AppendLine(culture, $"Atrium      {report.AtriumVersion}");
        text.AppendLine(culture, $"PostgreSQL  {report.Postgres.Major} on port {report.Postgres.Port}: {Name(report.Postgres.State)}");
        if (report.Stt is { } stt)
        {
            text.AppendLine(culture, $"Speech      {stt.Version} on port {stt.Port}: {Name(stt.State)}");
            text.AppendLine(culture, $"Models      {(stt.Models.Count == 0 ? None : string.Join(", ", stt.Models))}");
        }

        var nightly = report.Nightly.LastSuccess?.UtcDateTime.ToString(TimeFormat, culture) ?? Never;
        text.AppendLine(culture, $"Nightly     {nightly}{(report.Nightly.Stale ? StaleMark : string.Empty)}");
        text.AppendLine(culture, $"Recovery    {report.RecoveryKeyState.ToString().ToLowerInvariant()}{(report.RecoveryKeyState == RecoveryKeyState.Missing ? MissingMark : string.Empty)}");
        var second = report.SecondTarget;
        text.AppendLine(culture, $"Copy        {(second is not { Configured: true } ? NoSecondTarget : (second.LastCopy?.UtcDateTime.ToString(TimeFormat, culture) ?? Never) + (second.Stale ? StaleMark : string.Empty))}");
        foreach (var app in report.Apps)
        {
            text.AppendLine(culture, $"App         {app.Id} (database {app.Database})");
        }

        return text.ToString();
    }

    private static string Name(ServiceState state) => state.ToString().ToLowerInvariant();
}

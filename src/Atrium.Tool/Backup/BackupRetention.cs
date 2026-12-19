// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Constants;

namespace Atrium.Tool.Backup;

/// <summary>
/// Which backups of one app are due for deletion, decided from the file names alone. Nightly and app-made backups go after 14 days;
/// every other <c>pre-*</c> backup stays until 14 days after the next nightly that followed it. Never deleted: the newest backup of the
/// app, and a pre-upgrade or pre-delete backup younger than 24 hours. Callers run this only after the app's own backup just succeeded,
/// so a failing night never deletes older backups to make room.
/// </summary>
public static class BackupRetention
{
    public static IReadOnlyList<BackupFileName> Expired(IReadOnlyList<BackupFileName> files, DateTimeOffset now, int retentionDays)
    {
        var keep = TimeSpan.FromDays(retentionDays);
        var recent = TimeSpan.FromHours(AtriumDefaults.RecentProtectedHours);
        var newest = files.MaxBy(file => file.CreatedAt);
        var nightlies = files.Where(file => file.Reason == BackupReasons.Nightly).OrderBy(file => file.CreatedAt).ToList();
        return [.. files.Where(file => file != newest && IsExpired(file, now, keep, recent, nightlies))];
    }

    private static bool IsExpired(BackupFileName file, DateTimeOffset now, TimeSpan keep, TimeSpan recent, List<BackupFileName> nightlies)
    {
        if (file.Reason is BackupReasons.PreUpgrade or BackupReasons.PreDelete && now - file.CreatedAt < recent)
        {
            return false;
        }

        if (!BackupReasons.IsPre(file.Reason))
        {
            return now - file.CreatedAt > keep;
        }

        var next = nightlies.FirstOrDefault(nightly => nightly.CreatedAt > file.CreatedAt);
        return next is not null && now - next.CreatedAt > keep;
    }
}

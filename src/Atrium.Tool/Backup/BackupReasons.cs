// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

namespace Atrium.Tool.Backup;

public static class BackupReasons
{
    public const string Nightly = "nightly";
    public const string PreUpgrade = "pre-upgrade";
    public const string PreAppUpdate = "pre-app-update";
    public const string PreDelete = "pre-delete";
    public const string PreRestore = "pre-restore";
    public const string AppMade = "app-made";

    public static readonly IReadOnlyList<string> All = [Nightly, PreUpgrade, PreAppUpdate, PreDelete, PreRestore, AppMade];

    public static bool IsPre(string reason) => reason.StartsWith("pre-", StringComparison.Ordinal);
}

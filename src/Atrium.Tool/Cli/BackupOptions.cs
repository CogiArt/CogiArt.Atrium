// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Apps;

namespace Atrium.Tool.Cli;

/// <summary>
/// Arguments of <c>atrium backup</c>.
/// </summary>
/// <param name="Apps">The apps to back up; null means every registered app.</param>
/// <param name="Reason">Why the backup is made (nightly, pre-upgrade, pre-app-update, pre-delete, pre-restore).</param>
public sealed record BackupOptions(IReadOnlyList<AppId>? Apps, string Reason);

// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Apps;
using Atrium.Tool.Ensure;
using Atrium.Tool.Status;

namespace Atrium.Tool.Cli;

/// <summary>
/// The commands the command line dispatches to.
/// </summary>
/// <param name="LockProbe">Hidden Debug-only dev-lock-probe (hold milliseconds, record file); null where not available.</param>
/// <param name="RegisterApp">register-app; null leaves the command out.</param>
/// <param name="UnregisterApp">unregister-app (app, delete data); null leaves the command out.</param>
/// <param name="Remove">remove (delete data); null leaves the command out.</param>
/// <param name="Models">models add|remove; null leaves the command out.</param>
/// <param name="Backup">backup; null leaves the command out.</param>
/// <param name="Restore">restore; null leaves the command out.</param>
/// <param name="RotateRecoveryKey">rotate-recovery-key; null leaves the command out.</param>
/// <param name="BackupTarget">backup-target (new target or null to clear); null leaves the command out.</param>
/// <param name="DevProvision">dev-provision; null leaves the command out.</param>
public sealed record AtriumCommands(
    Func<EnsureOptions, int> Ensure,
    Func<StatusOptions, int> Status,
    Func<int, string, int>? LockProbe = null,
    Func<RegisterAppOptions, int>? RegisterApp = null,
    Func<AppId, bool, int>? UnregisterApp = null,
    Func<bool, int>? Remove = null,
    Func<DevProvisionOptions, int>? DevProvision = null,
    Func<ModelsOptions, int>? Models = null,
    Func<BackupOptions, int>? Backup = null,
    Func<Restore.RestoreOptions, int>? Restore = null,
    Func<int>? RotateRecoveryKey = null,
    Func<string?, int>? BackupTarget = null);

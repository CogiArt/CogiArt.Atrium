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
public sealed record AtriumCommands(
    Func<EnsureOptions, int> Ensure,
    Func<StatusOptions, int> Status,
    Func<int, string, int>? LockProbe = null,
    Func<RegisterAppOptions, int>? RegisterApp = null);

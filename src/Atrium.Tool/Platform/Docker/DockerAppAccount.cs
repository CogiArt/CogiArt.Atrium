// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Registry;

namespace Atrium.Tool.Platform.Docker;

/// <summary>
/// The uid and gid a registry entry names for an app container; an entry that names anything else is refused.
/// </summary>
public static class DockerAppAccount
{
    public static UnixAccount Of(AppEntry entry) =>
        UnixAccount.TryParse(entry.ServiceAccount, out var account)
            ? account
            : throw new AtriumToolException(
                AtriumExitCode.Error,
                $"The registry entry of '{entry.Id}' has the service account '{entry.ServiceAccount}', which is no numeric non-root uid[:gid]. Nothing was changed.");
}

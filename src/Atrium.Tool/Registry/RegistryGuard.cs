// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Cli;
using Atrium.Tool.Constants;

namespace Atrium.Tool.Registry;

/// <summary>
/// Refuses reference-count decisions (unregister, remove) on a registry that was read from atrium.json.bak: the backup may lack the
/// last registration, so deciding "last app gone" from it could remove a runtime another app still uses.
/// </summary>
public static class RegistryGuard
{
    public static void RefuseIfReadFromBackup(IRegistryStore store)
    {
        if (store.LastReadFromBackup)
        {
            throw new AtriumToolException(
                AtriumExitCode.Error,
                "atrium.json was unreadable and only its backup could be read; run atrium ensure to repair it first. Nothing was changed.");
        }
    }
}

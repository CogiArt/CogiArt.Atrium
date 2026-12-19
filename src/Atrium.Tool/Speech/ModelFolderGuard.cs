// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Paths;

namespace Atrium.Tool.Speech;

/// <summary>
/// Refuses a models folder that holds a junction or link: the speech account can write there, so Atrium neither changes rights nor
/// deletes through such an entry.
/// </summary>
public static class ModelFolderGuard
{
    public static void RefuseReparsePoints(string folder)
    {
        PathGuard.EnsureNoReparsePoint(folder);
        if (!Directory.Exists(folder))
        {
            return;
        }

        foreach (var entry in new DirectoryInfo(folder).EnumerateFileSystemInfos())
        {
            if (entry.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                throw new AtriumToolException(
                    AtriumExitCode.Error, $"{entry.FullName} is a junction or link inside the models folder; Atrium does not change it. Nothing was changed.");
            }

            if (entry is DirectoryInfo child)
            {
                RefuseReparsePoints(child.FullName);
            }
        }
    }
}

// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Cli;
using Atrium.Tool.Constants;

namespace Atrium.Tool.Paths;

/// <summary>
/// Refuses (exit 1) a path that is not absolute or where the path itself or any existing ancestor is a reparse point (junction,
/// symbolic link, mount point), so no Atrium write can be redirected into a folder an attacker chose.
/// </summary>
public static class PathGuard
{
    private const FileAttributes Missing = (FileAttributes)(-1);

    public static void EnsureNoReparsePoint(string path)
    {
        if (!Path.IsPathFullyQualified(path))
        {
            throw new AtriumToolException(AtriumExitCode.Error, $"'{path}' is not an absolute path; nothing was changed.");
        }

        for (var current = Path.GetFullPath(path); current is not null; current = Path.GetDirectoryName(current))
        {
            var entry = new FileInfo(current);
            var attributes = entry.Attributes;
            if ((attributes != Missing && attributes.HasFlag(FileAttributes.ReparsePoint)) || entry.LinkTarget is not null)
            {
                throw new AtriumToolException(
                    AtriumExitCode.Error,
                    $"'{current}' is a junction or symbolic link; Atrium refuses to use '{path}'. Nothing was changed.");
            }
        }
    }
}

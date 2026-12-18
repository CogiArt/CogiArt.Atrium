// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Cli;
using Atrium.Tool.Constants;

namespace Atrium.Tool.Paths;

/// <summary>
/// Refuses (exit 1) a path that is not an absolute local path (Windows: drive letter, never a UNC or device path) or where the path itself or any existing ancestor is a reparse point (junction,
/// symbolic link, mount point), so no Atrium write can be redirected into a folder an attacker chose.
/// </summary>
public static class PathGuard
{
    private const FileAttributes Missing = (FileAttributes)(-1);
    private const int DriveRootLength = 3;
    private const int DriveSeparatorIndex = 1;
    private const int RootSeparatorIndex = 2;
    private const char WindowsSeparator = '\\';
    private const char UnixSeparator = '/';
    private const string UnixNetworkPrefix = "//";
    private const char DriveSeparator = ':';

    public static void EnsureNoReparsePoint(string path)
    {
        if (!IsLocalAbsolute(path))
        {
            throw new AtriumToolException(AtriumExitCode.Error, $"'{path}' is not an absolute local path; nothing was changed.");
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

    public static bool IsLocalAbsolute(string path) =>
        OperatingSystem.IsWindows() ? IsWindowsDrivePath(path) : IsUnixAbsolutePath(path);

    public static bool IsWindowsDrivePath(string path) =>
        path.Length >= DriveRootLength
            && char.IsAsciiLetter(path[0])
            && path[DriveSeparatorIndex] == DriveSeparator
            && (path[RootSeparatorIndex] == WindowsSeparator || path[RootSeparatorIndex] == UnixSeparator);

    public static bool IsUnixAbsolutePath(string path) => path.StartsWith(UnixSeparator) && !path.StartsWith(UnixNetworkPrefix, StringComparison.Ordinal);
}

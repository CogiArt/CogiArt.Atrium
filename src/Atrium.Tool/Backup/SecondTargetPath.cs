// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Text.RegularExpressions;

namespace Atrium.Tool.Backup;

/// <summary>
/// Which paths may be the second backup target: an absolute folder on a drive (<c>D:\Backups</c>), a network share
/// (<c>\\server\share\folder</c>), or an absolute Unix path. Device paths (<c>\\?\</c>, <c>\\.\</c>) and relative paths are refused.
/// </summary>
public static partial class SecondTargetPath
{
    public static bool IsAcceptable(string path) =>
        !path.Contains("..", StringComparison.Ordinal) && (Drive().IsMatch(path) || Share().IsMatch(path) || UnixAbsolute().IsMatch(path));

    [GeneratedRegex(@"^[A-Za-z]:[\\/][^\0]*\z", RegexOptions.CultureInvariant)]
    private static partial Regex Drive();

    [GeneratedRegex(@"^\\\\[^\\/?.\0][^\\/\0]*\\[^\\/\0]+([\\/][^\0]*)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex Share();

    [GeneratedRegex(@"^/[^/\0][^\0]*\z", RegexOptions.CultureInvariant)]
    private static partial Regex UnixAbsolute();
}

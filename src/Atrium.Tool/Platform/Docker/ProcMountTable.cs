// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Globalization;
using System.Text.RegularExpressions;

namespace Atrium.Tool.Platform.Docker;

/// <summary>
/// The mount points of this container from <c>mountinfo</c> (proc(5)): the fifth field of each line, with blanks and backslashes
/// written as three octal digits.
/// </summary>
/// <param name="mountInfoFile">The mountinfo file; <see cref="DockerSettings.MountInfoFile"/> in the image.</param>
public sealed partial class ProcMountTable(string mountInfoFile) : IMountTable
{
    private const int MountPointField = 4;
    private const int OctalBase = 8;
    private const char Separator = '/';

    public bool IsMountPoint(string path)
    {
        var wanted = path.Length > 1 ? path.TrimEnd(Separator) : path;
        return File.ReadLines(mountInfoFile)
            .Select(line => line.Split(' '))
            .Any(fields => fields.Length > MountPointField && string.Equals(Unescape(fields[MountPointField]), wanted, StringComparison.Ordinal));
    }

    private static string Unescape(string field) =>
        OctalEscape().Replace(field, match => ((char)Convert.ToInt32(match.Groups[1].Value, OctalBase)).ToString(CultureInfo.InvariantCulture));

    [GeneratedRegex(@"\\([0-7]{3})", RegexOptions.CultureInvariant)]
    private static partial Regex OctalEscape();
}

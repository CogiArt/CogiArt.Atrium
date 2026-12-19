// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

namespace Atrium.Tool.Paths;

/// <summary>
/// Compares folders by their full path (case-insensitive on Windows): two folders overlap when they are the same or one lies inside the
/// other, so neither can be used for something the other one holds.
/// </summary>
public static class FolderOverlap
{
    private static readonly StringComparison PathComparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
    private static readonly char[] Separators = [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar];

    public static string Normalize(string path) => Path.GetFullPath(path).TrimEnd(Separators);

    /// <param name="folder">Folder to check.</param>
    /// <param name="reserved">Folders it may not overlap.</param>
    public static string? FirstClash(string folder, IEnumerable<string> reserved)
    {
        var full = Normalize(folder);
        return reserved.Select(Normalize).FirstOrDefault(other => Overlaps(full, other));
    }

    private static bool Overlaps(string first, string second) =>
        string.Equals(first, second, PathComparison) || IsInside(first, second) || IsInside(second, first);

    private static bool IsInside(string inner, string outer) => inner.StartsWith(outer + Path.DirectorySeparatorChar, PathComparison);
}

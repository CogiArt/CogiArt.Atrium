// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Shouldly;

namespace Atrium.Tool.Tests.Paths;

/// <summary>
/// Holds a real flock on a file, as another process could, and proves that a plain .NET read now fails.
/// </summary>
internal static class LockedFile
{
    internal static FileStream Hold(string path)
    {
        var holder = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.None);
        Should.Throw<IOException>(() => File.ReadAllText(path));
        return holder;
    }
}

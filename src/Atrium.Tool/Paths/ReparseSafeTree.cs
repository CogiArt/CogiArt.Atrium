// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

namespace Atrium.Tool.Paths;

/// <summary>
/// Deletes a folder tree without ever entering a reparse point: a junction, symbolic link or mount point found inside is removed as
/// a link only, so an administrator-run cleanup can never delete files outside the tree; read-only files are deleted too. Works the
/// same with and without elevation. Callers delete only trees no lower-privileged account can write into (no check-then-use race).
/// </summary>
public static class ReparseSafeTree
{
    public static void Delete(string root)
    {
        PathGuard.EnsureNoReparsePoint(root);
        DeleteContents(root);
        Directory.Delete(root, false);
    }

    private static void DeleteContents(string folder)
    {
        foreach (var entry in new DirectoryInfo(folder).EnumerateFileSystemInfos())
        {
            if (!entry.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                if (entry.Attributes.HasFlag(FileAttributes.ReadOnly))
                {
                    entry.Attributes &= ~FileAttributes.ReadOnly;
                }

                if (entry is DirectoryInfo directory)
                {
                    DeleteContents(directory.FullName);
                }
            }

            entry.Delete();
        }
    }
}

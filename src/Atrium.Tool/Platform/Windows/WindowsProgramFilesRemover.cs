// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Globalization;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Atrium.Tool.Ensure;
using Atrium.Tool.Paths;
using Microsoft.Extensions.Logging;

namespace Atrium.Tool.Platform.Windows;

/// <summary>
/// Deletes Atrium's program files without following junctions or links. A file that cannot be deleted because it is running (the
/// atrium.exe that "Installed apps" started for the removal) is moved out to a folder on the same volume (the Windows temp folder, or
/// beside the program folder when that is on another volume, because a running file cannot move across volumes) and marked for
/// deletion at the next restart, so the program folder itself disappears now; a file that cannot even be moved is marked in place.
/// </summary>
/// <param name="logger">Notes files left for the next restart.</param>
[SupportedOSPlatform("windows")]
public sealed class WindowsProgramFilesRemover(ILogger<WindowsProgramFilesRemover> logger) : IProgramFilesRemover
{
    private const int DelayUntilReboot = 0x4;
    private const string AsideFolderPrefix = "atrium-remove-";
    private const string TempFolder = "Temp";
    private const string UniqueFormat = "N";
    private const string NameSeparator = "-";

    public void Remove(string programBase)
    {
        if (!Directory.Exists(programBase))
        {
            return;
        }

        PathGuard.EnsureNoReparsePoint(programBase);
        var aside = Path.Combine(AsideParent(programBase), AsideFolderPrefix + Guid.NewGuid().ToString(UniqueFormat, CultureInfo.InvariantCulture));
        var complete = RemoveTree(new DirectoryInfo(programBase), aside);
        if (Directory.Exists(aside))
        {
            MoveFileEx(aside, null, DelayUntilReboot);
        }

        if (!complete)
        {
            logger.LogWarning("Some program files of Atrium are in use and are deleted at the next restart.");
        }
    }

    private static string AsideParent(string programBase)
    {
        var windowsTemp = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), TempFolder);
        var sameVolume = string.Equals(Path.GetPathRoot(windowsTemp), Path.GetPathRoot(Path.GetFullPath(programBase)), StringComparison.OrdinalIgnoreCase);
        return sameVolume ? windowsTemp : Path.GetDirectoryName(Path.GetFullPath(programBase))!;
    }

    private bool RemoveTree(DirectoryInfo folder, string aside)
    {
        var complete = true;
        foreach (var entry in folder.EnumerateFileSystemInfos().ToList())
        {
            if (!entry.Attributes.HasFlag(FileAttributes.ReparsePoint) && entry is DirectoryInfo child)
            {
                complete &= RemoveTree(child, aside);
                continue;
            }

            complete &= RemoveEntry(entry, aside);
        }

        return RemoveEntry(folder, aside) && complete;
    }

    private bool RemoveEntry(FileSystemInfo entry, string aside)
    {
        try
        {
            if (entry.Attributes.HasFlag(FileAttributes.ReadOnly))
            {
                entry.Attributes &= ~FileAttributes.ReadOnly;
            }

            entry.Delete();
            return true;
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            var target = entry is FileInfo ? MoveAside((FileInfo)entry, aside) : entry.FullName;
            if (!MoveFileEx(target, null, DelayUntilReboot))
            {
                logger.LogWarning("{Path} could not be deleted or marked for deletion: {Message}", entry.FullName, failure.Message);
            }

            return false;
        }
    }

    private static string MoveAside(FileInfo file, string aside)
    {
        try
        {
            Directory.CreateDirectory(aside);
            var target = Path.Combine(aside, Guid.NewGuid().ToString(UniqueFormat, CultureInfo.InvariantCulture) + NameSeparator + file.Name);
            file.MoveTo(target);
            return target;
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            return file.FullName;
        }
    }

    [DllImport("kernel32.dll", EntryPoint = "MoveFileExW", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool MoveFileEx(string existing, string? replacement, int flags);
}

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
/// atrium.exe that "Installed apps" started for the removal) is renamed in its own folder to a unique name and marked for deletion
/// at the next restart, together with the folders that then still hold it. Nothing leaves the admin-only program folder, and a new
/// installation before the restart is safe: it writes the original names, which no pending deletion names.
/// </summary>
/// <param name="logger">Notes files left for the next restart.</param>
[SupportedOSPlatform("windows")]
public sealed class WindowsProgramFilesRemover(ILogger<WindowsProgramFilesRemover> logger) : IProgramFilesRemover
{
    private const int DelayUntilReboot = 0x4;
    private const string PendingPrefix = "ignore.";
    private const string PendingSuffix = ".remove";
    private const string UniqueFormat = "N";

    public void Remove(string programBase)
    {
        if (!Directory.Exists(programBase))
        {
            return;
        }

        PathGuard.EnsureNoReparsePoint(programBase);
        if (!RemoveTree(new DirectoryInfo(programBase)))
        {
            logger.LogWarning("Some program files of Atrium are in use and are deleted at the next restart.");
        }
    }

    private bool RemoveTree(DirectoryInfo folder)
    {
        var complete = true;
        foreach (var entry in folder.EnumerateFileSystemInfos().ToList())
        {
            complete &= !entry.Attributes.HasFlag(FileAttributes.ReparsePoint) && entry is DirectoryInfo child
                ? RemoveTree(child)
                : RemoveEntry(entry);
        }

        return RemoveEntry(folder) && complete;
    }

    private bool RemoveEntry(FileSystemInfo entry)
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
            var target = entry is FileInfo file ? RenameInPlace(file) : entry.FullName;
            if (!MoveFileEx(target, null, DelayUntilReboot))
            {
                logger.LogWarning("{Path} could not be deleted or marked for deletion: {Message}", entry.FullName, failure.Message);
            }

            return false;
        }
    }

    private static string RenameInPlace(FileInfo file)
    {
        try
        {
            var target = Path.Combine(file.DirectoryName!, PendingPrefix + Guid.NewGuid().ToString(UniqueFormat, CultureInfo.InvariantCulture) + PendingSuffix);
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

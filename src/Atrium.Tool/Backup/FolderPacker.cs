// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.IO.Compression;
using Atrium.Tool.Constants;
using Microsoft.Extensions.Logging;

namespace Atrium.Tool.Backup;

/// <summary>
/// Packs the app's key ring folder, or its certificate and password files, into a zip held in memory. The app can write these places and
/// the nightly task reads them as SYSTEM into a section the app's own key opens, so a junction or link is never followed: such an entry
/// is skipped with a warning, only regular files are taken, and the count and the total size are limited (the rest is skipped, also
/// with a warning). A name never leaves the zip's root.
/// </summary>
/// <param name="logger">Reports what was skipped.</param>
public sealed class FolderPacker(ILogger logger)
{
    public byte[] PackFolder(string folder)
    {
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            var budget = new Budget();
            AddFolder(zip, new DirectoryInfo(folder), string.Empty, budget);
        }

        return buffer.ToArray();
    }

    public byte[] PackFiles(IEnumerable<(string Name, string Path)> files)
    {
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            var budget = new Budget();
            foreach (var (name, path) in files)
            {
                AddFile(zip, new FileInfo(path), name, budget);
            }
        }

        return buffer.ToArray();
    }

    private void AddFolder(ZipArchive zip, DirectoryInfo folder, string prefix, Budget budget)
    {
        foreach (var entry in folder.EnumerateFileSystemInfos())
        {
            if (entry.Attributes.HasFlag(FileAttributes.ReparsePoint) || entry.LinkTarget is not null)
            {
                logger.LogWarning("Skipped {Entry} in the key ring folder: it is a junction or link.", entry.Name);
            }
            else if (entry is DirectoryInfo directory)
            {
                AddFolder(zip, directory, prefix + directory.Name + "/", budget);
            }
            else if (entry is FileInfo file)
            {
                AddFile(zip, file, prefix + file.Name, budget);
            }
        }
    }

    private void AddFile(ZipArchive zip, FileInfo file, string name, Budget budget)
    {
        if (!file.Exists || file.Attributes.HasFlag(FileAttributes.ReparsePoint) || file.LinkTarget is not null)
        {
            logger.LogWarning("Skipped {File}: it is missing, a junction or a link.", name);
            return;
        }

        if (budget.Files >= AtriumDefaults.MaxKeyringFiles || budget.Bytes + file.Length > AtriumDefaults.MaxKeyringBytes)
        {
            logger.LogWarning("Skipped {File}: the key ring folder is larger than the limit.", name);
            return;
        }

        using var input = new FileStream(file.FullName, FileMode.Open, FileAccess.Read, FileShare.Read);
        using var output = zip.CreateEntry(name, CompressionLevel.Optimal).Open();
        input.CopyTo(output);
        budget.Files++;
        budget.Bytes += file.Length;
    }

    private sealed class Budget
    {
        public int Files { get; set; }

        public long Bytes { get; set; }
    }
}

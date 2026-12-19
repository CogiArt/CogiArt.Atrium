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
[System.Runtime.Versioning.SupportedOSPlatform("windows")]
public sealed class FolderPacker(ILogger logger)
{
    public byte[] PackFolder(string folder)
    {
        using var buffer = new MemoryStream();
        using (var zip = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            var budget = new Budget();
            AddFolder(zip, new DirectoryInfo(folder), string.Empty, budget, 0);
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

    private void AddFolder(ZipArchive zip, DirectoryInfo folder, string prefix, Budget budget, int depth)
    {
        if (depth > AtriumDefaults.MaxKeyringDepth)
        {
            logger.LogWarning("Skipped a folder in the key ring folder: it is nested too deep.");
            return;
        }

        foreach (var entry in folder.EnumerateFileSystemInfos())
        {
            if (++budget.Entries > AtriumDefaults.MaxKeyringFiles)
            {
                logger.LogWarning("Stopped reading the key ring folder: it has too many entries.");
                return;
            }

            if (entry.Attributes.HasFlag(FileAttributes.ReparsePoint) || entry.LinkTarget is not null)
            {
                logger.LogWarning("Skipped {Entry} in the key ring folder: it is a junction or link.", entry.Name);
            }
            else if (entry is DirectoryInfo directory)
            {
                AddFolder(zip, directory, prefix + directory.Name + "/", budget, depth + 1);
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
        if (!FinalPath.IsExpected(input.SafeFileHandle, file.FullName))
        {
            logger.LogWarning("Skipped {File}: its real path is not where it was expected.", name);
            return;
        }

        using var output = zip.CreateEntry(name, CompressionLevel.Optimal).Open();
        var remaining = AtriumDefaults.MaxKeyringBytes - budget.Bytes;
        var copied = CopyAtMost(input, output, remaining);
        budget.Files++;
        budget.Bytes += copied;
    }

    private static long CopyAtMost(Stream input, Stream output, long limit)
    {
        var buffer = new byte[AtriumDefaults.CopyBufferBytes];
        long total = 0;
        int read;
        while (total < limit && (read = input.Read(buffer, 0, (int)Math.Min(buffer.Length, limit - total))) > 0)
        {
            output.Write(buffer, 0, read);
            total += read;
        }

        return total;
    }

    private sealed class Budget
    {
        public int Files { get; set; }

        public int Entries { get; set; }

        public long Bytes { get; set; }
    }
}

// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.IO.Compression;
using Atrium.Tool.Constants;
using Atrium.Tool.Paths;
using Microsoft.Extensions.Logging;

namespace Atrium.Tool.Restore;

/// <summary>
/// Puts back the key ring folder and the certificate files of an app that are missing on this computer. An existing, non-empty key ring
/// folder and an existing file are never overwritten, a zip entry never leaves its target folder, nothing is followed through a link,
/// the key ring is first extracted next to its folder and moved in only when complete, and everything restored is readable by
/// administrators only; the app's installer grants its own service access afterwards.
/// </summary>
public static class RestoredFiles
{
    private const string CertificateEntry = "certificate";
    private const string PasswordEntry = "password";
    private const string WorkSuffix = ".restoring";

    public static void PutBackFolder(string folder, byte[] zip, IAclWriter acl, ILogger logger)
    {
        PathGuard.EnsureNoReparsePoint(folder);
        if (Directory.Exists(folder) && Directory.EnumerateFileSystemEntries(folder).Any())
        {
            logger.LogInformation("The key ring folder {Folder} already holds files; it was left as it is.", folder);
            return;
        }

        var work = folder + WorkSuffix;
        PathGuard.EnsureNoReparsePoint(work);
        if (Directory.Exists(work))
        {
            Directory.Delete(work, true);
        }

        acl.SetExclusive(work, WindowsAtriumLayout.AdminAcl);
        var root = Path.GetFullPath(work) + Path.DirectorySeparatorChar;
        using var archive = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read);
        if (archive.Entries.Sum(entry => entry.Length) > AtriumDefaults.MaxKeyringBytes || archive.Entries.Count > AtriumDefaults.MaxKeyringFiles)
        {
            throw new InvalidDataException("The key ring in the backup is larger than the limit.");
        }

        foreach (var entry in archive.Entries.Where(candidate => candidate.Name.Length > 0))
        {
            var target = Path.GetFullPath(Path.Combine(work, entry.FullName));
            if (!target.StartsWith(root, StringComparison.OrdinalIgnoreCase))
            {
                logger.LogWarning("Skipped a backup entry that points outside the key ring folder.");
                continue;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            using var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None);
            using var input = entry.Open();
            input.CopyTo(output);
        }

        if (Directory.Exists(folder))
        {
            Directory.Delete(folder);
        }

        Directory.Move(work, folder);
    }

    public static void PutBackCertificate(string certificateFile, string passwordFile, byte[] zip, IAclWriter acl, ILogger logger)
    {
        using var archive = new ZipArchive(new MemoryStream(zip), ZipArchiveMode.Read);
        foreach (var (name, target) in new[] { (CertificateEntry, certificateFile), (PasswordEntry, passwordFile) })
        {
            var entry = archive.GetEntry(name);
            if (entry is null || File.Exists(target))
            {
                continue;
            }

            var folder = Path.GetDirectoryName(Path.GetFullPath(target))!;
            PathGuard.EnsureNoReparsePoint(target);
            Directory.CreateDirectory(folder);
            using (var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var input = entry.Open())
            {
                input.CopyTo(output);
            }

            acl.SetExclusiveFile(target, WindowsAtriumLayout.AdminAcl);
        }

        logger.LogInformation("Certificate files that were missing were put back.");
    }
}

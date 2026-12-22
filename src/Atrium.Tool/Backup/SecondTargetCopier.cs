// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Constants;
using Atrium.Tool.Paths;
using Microsoft.Extensions.Logging;

namespace Atrium.Tool.Backup;

/// <summary>
/// Copies the finished backup files of one app to the second target, <c>&lt;target&gt;\&lt;app&gt;\</c>. It only copies: a file that is there
/// with the same size is skipped, nothing at the target is ever deleted or changed (the customer decides how long copies are kept),
/// <c>app-made\</c> and every link are left out, and a file appears under its final name only when it is complete (.partial, then rename).
/// The files are encrypted already, so the target needs no protection of its own. Returns false when anything could not be copied.
/// </summary>
/// <param name="logger">Receives what was copied or failed.</param>
public sealed class SecondTargetCopier(ILogger<SecondTargetCopier> logger)
{
    public bool Copy(string app, string appFolder, string target)
    {
        var folder = Path.Combine(target, app);
        try
        {
            Directory.CreateDirectory(folder);
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(failure, "The second backup target {Target} cannot be used: {Message}", target, ToolText.Clean(failure.Message));
            return false;
        }

        var allCopied = true;
        foreach (var path in Directory.EnumerateFiles(appFolder, "*" + AtriumNames.BackupFileExtension))
        {
            var info = new FileInfo(path);
            if (BackupFileName.TryParse(info.Name) is null || info.Attributes.HasFlag(FileAttributes.ReparsePoint) || info.LinkTarget is not null)
            {
                continue;
            }

            allCopied &= CopyOne(info, Path.Combine(folder, info.Name));
        }

        return allCopied;
    }

    private bool CopyOne(FileInfo source, string destination)
    {
        if (File.Exists(destination) && new FileInfo(destination).Length == source.Length)
        {
            return true;
        }

        var partial = destination + AtriumNames.PartialSuffix;
        try
        {
            UnlockedFile.Copy(source.FullName, partial);
            File.Move(partial, destination, overwrite: true);
            logger.LogInformation("Copied {File} to the second backup target.", source.Name);
            return true;
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(failure, "{File} could not be copied to the second backup target: {Message}", source.Name, ToolText.Clean(failure.Message));
            DeleteQuietly(partial);
            return false;
        }
    }

    private static void DeleteQuietly(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
        }
    }
}

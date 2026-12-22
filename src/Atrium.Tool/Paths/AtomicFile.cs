// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Globalization;
using Atrium.Tool.Constants;

namespace Atrium.Tool.Paths;

/// <summary>
/// Writes a small file all at once: the content goes to a uniquely named partial file next to it (created new, flushed to disk), which
/// is then moved into place, so a reader never sees half a file and a crash leaves at most a partial file. The partial name starts with
/// "ignore.", the prefix the .NET key-per-file configuration skips, so a running app never reads it as a setting. Every path is checked
/// for reparse points first. On Unix the partial is readable by its owner only while it is written, so nobody else can lock it, and gets
/// its final mode before the rename.
/// </summary>
public static class AtomicFile
{
    private const string PartialPrefix = "ignore.";
    private const string UniqueFormat = "N";

    /// <param name="path">Final file path.</param>
    /// <param name="content">Bytes to write.</param>
    /// <param name="overwrite">Replace an existing file; without it an existing file wins and false is returned.</param>
    /// <param name="prepare">Gives the finished partial its final owner and mode; by default everyone may read it, as far as its folder allows.</param>
    public static bool Write(string path, byte[] content, bool overwrite, Action<string>? prepare = null)
    {
        var partial = Path.Combine(
            Path.GetDirectoryName(Path.GetFullPath(path))!,
            PartialPrefix + Path.GetFileName(path) + "." + Guid.NewGuid().ToString(UniqueFormat, CultureInfo.InvariantCulture) + AtriumNames.PartialSuffix);
        PathGuard.EnsureNoReparsePoint(path);
        PathGuard.EnsureNoReparsePoint(partial);
        try
        {
            using (var stream = PrivateFile.CreateNew(partial))
            {
                stream.Write(content);
                stream.Flush(flushToDisk: true);
            }

            (prepare ?? PrivateFile.AllowEveryoneToRead)(partial);
            try
            {
                File.Move(partial, path, overwrite);
                return true;
            }
            catch (IOException) when (!overwrite && File.Exists(path))
            {
                return false;
            }
        }
        finally
        {
            File.Delete(partial);
        }
    }
}

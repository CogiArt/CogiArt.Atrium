// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Text;
using Atrium.Tool.Paths;

namespace Atrium.Tool.Secrets;

/// <summary>
/// Writes a secret into a file inside a folder whose ACL the caller already set (the file inherits it); refuses a junction or link
/// in the path and replaces an existing file instead of writing through it. On Linux the file is created 0600.
/// </summary>
public static class SecretFile
{
    private const UnixFileMode OwnerOnly = UnixFileMode.UserRead | UnixFileMode.UserWrite;
    private static readonly Encoding Utf8WithoutBom = new UTF8Encoding(false);

    public static void Write(string path, string secret)
    {
        PathGuard.EnsureNoReparsePoint(path);
        if (File.Exists(path))
        {
            File.Delete(path);
        }

        var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, Share = FileShare.None };
        if (!OperatingSystem.IsWindows())
        {
            options.UnixCreateMode = OwnerOnly;
        }

        using var stream = new FileStream(path, options);
        stream.Write(Utf8WithoutBom.GetBytes(secret));
        stream.Flush(true);
    }

    public static string Read(string path)
    {
        PathGuard.EnsureNoReparsePoint(path);
        return File.ReadAllText(path, Utf8WithoutBom);
    }
}

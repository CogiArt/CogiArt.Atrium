// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Atrium.Tool.Paths;

/// <summary>
/// Reads a file without taking a file lock. On Linux, .NET takes an flock on every file it opens by path, so anyone who can open a
/// file can make such a read fail by locking it. A handle from open(2) is not locked by .NET. Elsewhere these are the reads of
/// <see cref="File"/>. Use it for every file another account can open.
/// </summary>
public static class UnlockedFile
{
    private const string LibC = "libc";
    private const int OpenReadOnly = 0;
    private const int OpenCloseOnExec = 0x80000;
    private const int PermissionDeniedByPolicy = 1;
    private const int NoSuchEntry = 2;
    private const int Interrupted = 4;
    private const int PermissionDenied = 13;

    /// <param name="path">Absolute path of the file.</param>
    public static FileStream OpenRead(string path) =>
        OperatingSystem.IsLinux() ? new FileStream(Open(path), FileAccess.Read) : File.OpenRead(path);

    public static string ReadAllText(string path)
    {
        using var reader = Reader(path);
        return reader.ReadToEnd();
    }

    public static IEnumerable<string> ReadLines(string path)
    {
        using var reader = Reader(path);
        while (reader.ReadLine() is { } line)
        {
            yield return line;
        }
    }

    public static byte[] ReadAllBytes(string path)
    {
        using var stream = OpenRead(path);
        using var content = new MemoryStream();
        stream.CopyTo(content);
        return content.ToArray();
    }

    /// <summary>
    /// Copies over an existing destination and keeps the source's write time, like <see cref="File.Copy(string, string, bool)"/>. On Linux
    /// an existing destination is deleted and created again (never written into, so a lock on it does not matter), private while it is
    /// filled and readable afterwards; some network targets refuse file modes or times, which is ignored.
    /// </summary>
    public static void Copy(string source, string destination)
    {
        if (!OperatingSystem.IsLinux())
        {
            File.Copy(source, destination, overwrite: true);
            return;
        }

        File.Delete(destination);
        using (var input = OpenRead(source))
        using (var output = PrivateFile.CreateNew(destination))
        {
            input.CopyTo(output);
        }

        WhereAllowed(() => PrivateFile.AllowEveryoneToRead(destination));
        WhereAllowed(() => File.SetLastWriteTimeUtc(destination, File.GetLastWriteTimeUtc(source)));
    }

    private static void WhereAllowed(Action change)
    {
        try
        {
            change();
        }
        catch (Exception refused) when (refused is UnauthorizedAccessException or IOException)
        {
        }
    }

    private static StreamReader Reader(string path) => new(OpenRead(path), Encoding.UTF8, detectEncodingFromByteOrderMarks: true);

    private static SafeFileHandle Open(string path)
    {
        while (true)
        {
            var descriptor = OpenDescriptor(path, OpenReadOnly | OpenCloseOnExec);
            if (descriptor >= 0)
            {
                return new SafeFileHandle(descriptor, ownsHandle: true);
            }

            var error = Marshal.GetLastPInvokeError();
            if (error != Interrupted)
            {
                throw Failure(path, error);
            }
        }
    }

    private static Exception Failure(string path, int error)
    {
        var message = $"Cannot open '{path}': {Marshal.GetPInvokeErrorMessage(error)}";
        return error switch
        {
            NoSuchEntry => new FileNotFoundException(message, path),
            PermissionDenied or PermissionDeniedByPolicy => new UnauthorizedAccessException(message),
            _ => new IOException(message),
        };
    }

    [DllImport(LibC, EntryPoint = "open", SetLastError = true)]
    private static extern int OpenDescriptor([MarshalAs(UnmanagedType.LPUTF8Str)] string path, int flags);
}

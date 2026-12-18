// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Globalization;
using System.Text;
using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Paths;

namespace Atrium.Tool.Logging;

/// <summary>
/// Appends each entry as one line to atrium-&lt;yyyy-MM-dd&gt;.log in the given folder, the date taken from the entry's local time;
/// the file is shared for writing with other atrium processes and created owner-only (0600) on Linux. A log folder or file that is
/// (or lies below) a junction or symbolic link is refused with an I/O error, which the logger skips.
/// </summary>
/// <param name="directory">Existing log folder, created with its ACL by the Atrium layout.</param>
public sealed class FileLogSink(string directory) : ILogSink
{
    private const string DateFormat = "yyyy-MM-dd";
    private const UnixFileMode OwnerOnly = UnixFileMode.UserRead | UnixFileMode.UserWrite;
    private static readonly Encoding Utf8WithoutBom = new UTF8Encoding(false);

    private readonly Lock _gate = new();

    public static string FileNameFor(DateTimeOffset timestamp) =>
        AtriumPaths.LogFilePrefix + timestamp.ToString(DateFormat, CultureInfo.InvariantCulture) + AtriumPaths.LogFileExtension;

    public void Write(LogRecord record)
    {
        var options = new FileStreamOptions { Mode = FileMode.Append, Access = FileAccess.Write, Share = FileShare.ReadWrite };
        if (!OperatingSystem.IsWindows())
        {
            options.UnixCreateMode = OwnerOnly;
        }

        var path = Path.Combine(directory, FileNameFor(record.Timestamp));
        try
        {
            PathGuard.EnsureNoReparsePoint(path);
        }
        catch (AtriumToolException refused)
        {
            throw new IOException(refused.Message, refused);
        }

        var bytes = Utf8WithoutBom.GetBytes(record.ToLine() + Environment.NewLine);
        lock (_gate)
        {
            using var stream = new FileStream(path, options);
            stream.Write(bytes);
        }
    }
}

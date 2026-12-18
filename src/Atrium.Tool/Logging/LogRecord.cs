// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Globalization;
using Microsoft.Extensions.Logging;

namespace Atrium.Tool.Logging;

/// <summary>
/// One log entry after secret redaction, as every sink receives it; as a line, continuation lines are indented so a line break in
/// logged data cannot forge a new entry.
/// </summary>
/// <param name="Timestamp">Local time of the entry; its date selects the log file.</param>
/// <param name="Level">Severity of the entry.</param>
/// <param name="Category">Logger category, usually the type name of the writing component.</param>
/// <param name="Message">Formatted and already redacted text, including exception details.</param>
public sealed record LogRecord(DateTimeOffset Timestamp, LogLevel Level, string Category, string Message)
{
    private const string TimestampFormat = "yyyy-MM-ddTHH:mm:ss.fffzzz";
    private const string WindowsLineBreak = "\r\n";
    private const string CarriageReturn = "\r";
    private const string LineFeed = "\n";
    private const string ContinuationLineStart = "\n    ";

    public string ToLine()
    {
        var body = Message
            .Replace(WindowsLineBreak, LineFeed, StringComparison.Ordinal)
            .Replace(CarriageReturn, LineFeed, StringComparison.Ordinal)
            .Replace(LineFeed, ContinuationLineStart, StringComparison.Ordinal);
        return $"{Timestamp.ToString(TimestampFormat, CultureInfo.InvariantCulture)} {Level} {Category}: {body}";
    }
}

// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Globalization;
using System.Text;
using Microsoft.Extensions.Logging;

namespace Atrium.Tool.Logging;

/// <summary>
/// One log entry after secret redaction, as every sink receives it; as a line, every line break (also
/// Unicode and vertical ones) starts an indented continuation line and other control characters are replaced, so logged data
/// can neither forge a new entry nor send terminal escape sequences.
/// </summary>
/// <param name="Timestamp">Local time of the entry; its date selects the log file.</param>
/// <param name="Level">Severity of the entry.</param>
/// <param name="Category">Logger category, usually the type name of the writing component.</param>
/// <param name="Message">Formatted and already redacted text, including exception details.</param>
public sealed record LogRecord(DateTimeOffset Timestamp, LogLevel Level, string Category, string Message)
{
    private const string TimestampFormat = "yyyy-MM-ddTHH:mm:ss.fffzzz";
    private const string WindowsLineBreak = "\r\n";
    private const char LineFeed = '\n';
    private const char Tab = '\t';
    private const char Replacement = '?';
    private const string ContinuationIndent = "    ";
    private static readonly char[] LineBreaks = ['\r', '\v', '\f', '\u0085', '\u2028', '\u2029'];

    public string ToLine()
    {
        var body = new StringBuilder();
        foreach (var character in Message.Replace(WindowsLineBreak, LineFeed.ToString(), StringComparison.Ordinal))
        {
            if (character == LineFeed || LineBreaks.Contains(character))
            {
                body.Append(LineFeed).Append(ContinuationIndent);
            }
            else
            {
                body.Append(char.IsControl(character) && character != Tab ? Replacement : character);
            }
        }

        return $"{Timestamp.ToString(TimestampFormat, CultureInfo.InvariantCulture)} {Level} {Category}: {body}";
    }
}

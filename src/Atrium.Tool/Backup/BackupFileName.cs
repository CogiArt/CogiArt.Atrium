// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Globalization;
using System.Text.RegularExpressions;
using Atrium.Tool.Constants;

namespace Atrium.Tool.Backup;

/// <summary>
/// A backup file's name <c>&lt;app&gt;-&lt;yyyyMMdd&gt;-&lt;HHmmss&gt;-&lt;reason&gt;.atrbak</c>; the time is UTC. Retention and the index go by this name, never by what is written inside
/// the file (the header is not authenticated as a whole and an app can write files of its own).
/// </summary>
/// <param name="App">App id.</param>
/// <param name="CreatedAt">UTC time of the snapshot.</param>
/// <param name="Reason">One of <see cref="BackupReasons"/>.</param>
public sealed partial record BackupFileName(string App, DateTimeOffset CreatedAt, string Reason)
{
    private const string TimeFormat = "yyyyMMdd-HHmmss";

    public string FileName => string.Create(CultureInfo.InvariantCulture, $"{App}-{CreatedAt.UtcDateTime.ToString(TimeFormat, CultureInfo.InvariantCulture)}-{Reason}{AtriumNames.BackupFileExtension}");

    public static BackupFileName? TryParse(string fileName)
    {
        var match = NamePattern().Match(fileName);
        if (!match.Success
            || !DateTimeOffset.TryParseExact(match.Groups["time"].Value, TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var time)
            || !BackupReasons.All.Contains(match.Groups["reason"].Value))
        {
            return null;
        }

        return new BackupFileName(match.Groups["app"].Value, time, match.Groups["reason"].Value);
    }

    [GeneratedRegex(@"^(?<app>[a-z][a-z0-9_]{1,29})-(?<time>[0-9]{8}-[0-9]{6})-(?<reason>[a-z-]+)\.atrbak\z", RegexOptions.CultureInvariant)]
    private static partial Regex NamePattern();
}

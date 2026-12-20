// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Text.RegularExpressions;
using Atrium.Tool.Cli;
using Atrium.Tool.Constants;

namespace Atrium.Tool.Apps;

/// <summary>
/// The pin an app installer passes with <c>--atrium-min-version</c>: the installed Atrium must be at least that version, otherwise the
/// registration stops before anything is changed (exit 13).
/// </summary>
public static partial class AtriumMinVersion
{
    public static void Require(string? minimum, string installed)
    {
        if (minimum is null)
        {
            return;
        }

        if (!Pattern().IsMatch(minimum))
        {
            throw new AtriumToolException(AtriumExitCode.Usage, $"'{minimum}' is not a version (major.minor.patch).");
        }

        if (Version.TryParse(installed, out var have) && Version.Parse(minimum) > have)
        {
            throw new AtriumToolException(
                AtriumExitCode.AtriumTooOld,
                $"The app needs Atrium {minimum} or newer, but {installed} is installed; run atrium ensure from a newer payload first. Nothing was changed.");
        }
    }

    [GeneratedRegex(@"^[0-9]+\.[0-9]+\.[0-9]+\z", RegexOptions.CultureInvariant)]
    private static partial Regex Pattern();
}

// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Text.RegularExpressions;
using Atrium.Tool.Cli;
using Atrium.Tool.Constants;

namespace Atrium.Tool.Apps;

/// <summary>
/// The one rule for every name an app id or database turns into (database, role, folder, secrets file): ASCII lower case letter,
/// then 1-29 lower case letters, digits or underscores; never a reserved name nor one starting with a reserved prefix. Anything else
/// is a usage error (exit 2) before anything is created.
/// </summary>
internal static partial class IdentifierRule
{
    internal static string Check(string? raw, string what)
    {
        if (raw is null || !Pattern().IsMatch(raw))
        {
            throw Refuse(raw, what, "must be 2-30 characters: a lower case letter, then lower case letters, digits or underscores");
        }

        if (ReservedNames.Identifiers.Contains(raw))
        {
            throw Refuse(raw, what, "is reserved");
        }

        if (ReservedNames.IdentifierPrefixes.Any(prefix => raw.StartsWith(prefix, StringComparison.Ordinal)))
        {
            throw Refuse(raw, what, "starts with a reserved prefix");
        }

        if (ReservedNames.IdentifierInfixes.Any(infix => raw.Contains(infix, StringComparison.Ordinal))
            || ReservedNames.IdentifierSuffixes.Any(suffix => raw.EndsWith(suffix, StringComparison.Ordinal)))
        {
            throw Refuse(raw, what, "looks like a name Atrium derives for retained or restored databases");
        }

        return raw;
    }

    private static AtriumToolException Refuse(string? raw, string what, string reason) =>
        new(AtriumExitCode.Usage, $"The {what} '{Printable(raw)}' {reason}; nothing was created.");

    private static string Printable(string? raw) =>
        raw is null ? string.Empty : new string(raw.Select(character => char.IsControl(character) ? '?' : character).ToArray());

    [GeneratedRegex(@"^[a-z][a-z0-9_]{1,29}\z", RegexOptions.CultureInvariant)]
    private static partial Regex Pattern();
}

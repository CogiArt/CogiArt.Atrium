// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

namespace Atrium.Architecture.Tests;

/// <summary>
/// Reports a product source file whose path or content contains the name "Klacks" (the speech service Klacks.Stt is allowed) or a
/// forbidden whole word (retired names and other products' single-word names, case-sensitive in Pascal, lower and upper case); only
/// the file that lists the foreign services Atrium must never touch may name Klacks services.
/// </summary>
internal static class ProductNameRule
{
    internal const string ForeignServiceNamesPath = "src/Atrium.Tool/Constants/ForeignServiceNames.cs";

    private const string ForbiddenName = "Klacks";

    private static readonly string[] AllowedSpeechNames = ["Klacks.Stt", "klacks-stt"];

    internal static bool Offends(string relativePath, string content) =>
        !string.Equals(relativePath, ForeignServiceNamesPath, StringComparison.Ordinal)
        && (NamesKlacks(relativePath) || NamesKlacks(content) || ForbiddenWholeWords.IsMatchIn(relativePath) || ForbiddenWholeWords.IsMatchIn(content));

    private static bool NamesKlacks(string text)
    {
        var rest = text;
        foreach (var allowed in AllowedSpeechNames)
        {
            rest = rest.Replace(allowed, string.Empty, StringComparison.Ordinal);
        }

        return rest.Contains(ForbiddenName, StringComparison.OrdinalIgnoreCase);
    }
}
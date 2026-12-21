// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Text.Json;
using System.Text.RegularExpressions;

namespace Atrium.Architecture.Tests;

/// <summary>
/// The whole-word names the product source must never contain, read from rename/rename-stamp.json (retired names) and rename/frozen.json
/// (single-word names of other products); no name is written into the tests.
/// </summary>
internal static class ForbiddenWholeWords
{
    private const string RenameFolder = "rename";
    private const string StampFile = "rename-stamp.json";
    private const string FrozenFile = "frozen.json";
    private const string RetiredProperty = "retired";
    private const string FrozenProperty = "frozen";
    private const string SingleWordPattern = "^[A-Za-z]+$";
    private const string KlacksPrefix = "Klacks";

    private static readonly Lazy<IReadOnlyList<string>> Words = new(Load);

    private static readonly Lazy<Regex> Pattern = new(() => new Regex(
        @"\b(?:" + string.Join("|", Words.Value.SelectMany(Variants).Select(Regex.Escape)) + @")\b",
        RegexOptions.CultureInvariant));

    internal static IReadOnlyList<string> All => Words.Value;

    internal static bool IsMatchIn(string text) => Pattern.Value.IsMatch(text);

    private static IEnumerable<string> Variants(string word) =>
        [word, word.ToLowerInvariant(), word.ToUpperInvariant()];

    private static IReadOnlyList<string> Load()
    {
        var folder = Path.Combine(RepositoryPaths.RepositoryRoot(), RenameFolder);
        var words = new List<string>();
        words.AddRange(ReadList(Path.Combine(folder, StampFile), RetiredProperty));
        words.AddRange(ReadList(Path.Combine(folder, FrozenFile), FrozenProperty)
            .Where(entry => Regex.IsMatch(entry, SingleWordPattern, RegexOptions.CultureInvariant)
                && !entry.StartsWith(KlacksPrefix, StringComparison.Ordinal)));
        return words.Distinct(StringComparer.Ordinal).ToList();
    }

    private static List<string> ReadList(string path, string property)
    {
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        return document.RootElement.TryGetProperty(property, out var list)
            ? list.EnumerateArray().Select(item => item.GetString() ?? string.Empty).Where(item => item.Length > 0).ToList()
            : [];
    }
}
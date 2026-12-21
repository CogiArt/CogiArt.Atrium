// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only


using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Atrium.Architecture.Tests;

/// <summary>
/// Guard for the product rename: fails when a file outside rename/keep.json still contains an old product word or a retired name,
/// or when rename/keep.json is malformed.
/// All names come from the repo files written by rename.ps1 (rename-stamp.json, legacy-names.json) and the copies placed by the tool
/// (frozen.json, concept-words.json); no product name is written into this test.
/// </summary>
/// <remarks>
/// Scanned files: git ls-files (tracked plus untracked, not ignored); skipped: rename/**, binary (NUL in the first 8 KB), files over 5 MB, lock files, build folders.
/// Semantics follow the rename tool: paths (glob, / separators, ** any depth) keep whole files; paths + lineRegex keep matching lines; paths + tokenRegex mask matching spans; without paths the regex applies to all files.
/// </remarks>
[TestFixture]
public class ResidueGuardTests
{
    private const string RenameFolder = "rename";
    private const string StampFile = "rename-stamp.json";
    private const string LegacyNamesFile = "legacy-names.json";
    private const string KeepFile = "keep.json";
    private const string FrozenFile = "frozen.json";
    private const string ConceptWordsFile = "concept-words.json";
    private const int BinaryProbeBytes = 8192;
    private const long MaxFileBytes = 5L * 1024 * 1024;
    private const int MaxReportedLines = 100;
    private const int MaxLineExcerpt = 140;

    private static readonly string[] SkippedFolders = [".git", "node_modules", "bin", "obj", "dist", "target", ".angular", "TestResults", "artifacts", "publish"];
    private static readonly string[] SkippedFileNames = ["package-lock.json", "pnpm-lock.yaml", "Cargo.lock"];

    private static readonly Lazy<string> RepoRoot = new(FindRepoRoot);

    [Test]
    public void No_file_outside_keep_json_contains_an_old_product_word_or_a_retired_name()
    {
        var keep = LoadKeep();
        if (keep.Problems.Count > 0)
        {
            Assert.Fail("rename/keep.json is invalid, see Keep_json_is_valid: " + string.Join("; ", keep.Problems));
        }

        using var stamp = ReadJson(StampFile);
        if (stamp is null)
        {
            Assert.Fail("rename/rename-stamp.json is missing. Run: pwsh -File scripts/rename/rename.ps1 -Mode stamp -Repo <this repo> -Slot <slots>");
            return;
        }

        using var legacy = ReadJson(LegacyNamesFile);
        var rules = BuildRules(stamp.RootElement, legacy?.RootElement);
        var frozen = ReadStringList(FrozenFile, "frozen");
        var concept = ReadConceptEntries();

        var offenders = new List<string>();
        foreach (var relative in ListScannedFiles())
        {
            if (keep.IsWholeFileKept(relative))
            {
                continue;
            }

            var lineKeeps = keep.LineRegexesFor(relative);
            var tokenKeeps = keep.TokenRegexesFor(relative);
            var lines = File.ReadAllText(Path.Combine(RepoRoot.Value, relative)).Split('\n');
            for (var index = 0; index < lines.Length; index++)
            {
                var line = lines[index].TrimEnd('\r');
                if (lineKeeps.Any(regex => regex.IsMatch(line)))
                {
                    continue;
                }

                var masked = MaskRegexes(MaskLiterals(line, frozen), tokenKeeps);
                foreach (var rule in rules)
                {
                    var allowlist = rule.Word is null ? EmptyConcept : ConceptFor(concept, rule.Word);
                    if (allowlist.LinePatterns.Any(regex => regex.IsMatch(line)))
                    {
                        continue;
                    }

                    var scan = MaskLiterals(masked, allowlist.Phrases);
                    foreach (Match match in rule.Pattern.Matches(scan))
                    {
                        if (rule.CheckIdentifier && allowlist.IsAllowed(EnclosingIdentifier(line, match.Index, match.Length)))
                        {
                            continue;
                        }

                        offenders.Add(Describe(relative, index + 1, match.Value, line));
                    }
                }
            }
        }

        FailWithList("Old product words or retired names found outside rename/keep.json. Run the rename tool (apply) or, for a deliberate exception, add a reviewed entry to rename/keep.json (or concept-words.json for a professional word):", offenders.Distinct().ToList());
    }

    [Test]
    public void Keep_json_is_valid()
    {
        var keep = LoadKeep();

        FailWithList("rename/keep.json is invalid (every entry needs a unique id, a non-empty reason and at least one of paths, lineRegex, tokenRegex):", keep.Problems);
    }

    private static readonly ConceptRules EmptyConcept = new([], [], [], []);

    private sealed record Rule(string Token, Regex Pattern, string? Word, bool CheckIdentifier);

    private sealed record ConceptRules(HashSet<string> Identifiers, List<Regex> IdentifierPatterns, List<string> Phrases, List<Regex> LinePatterns)
    {
        public bool IsAllowed(string identifier) =>
            Matches(identifier) || (identifier.Length > 0 && char.IsLower(identifier[0]) && Matches(char.ToUpperInvariant(identifier[0]) + identifier[1..]));

        private bool Matches(string identifier) =>
            Identifiers.Contains(identifier) || IdentifierPatterns.Any(regex => regex.IsMatch(identifier));
    }

    private sealed record KeepEntry(string Id, string Reason, List<Regex> Paths, Regex? LineRegex, Regex? TokenRegex)
    {
        public bool AppliesTo(string path) => Paths.Count == 0 || Paths.Any(regex => regex.IsMatch(path));
    }

    private sealed record KeepSet(List<KeepEntry> Entries, List<string> Problems)
    {
        public bool IsWholeFileKept(string path) =>
            Entries.Any(entry => entry.Paths.Count > 0 && entry.LineRegex is null && entry.TokenRegex is null && entry.AppliesTo(path));

        public List<Regex> LineRegexesFor(string path) =>
            Entries.Where(entry => entry.LineRegex is not null && entry.AppliesTo(path)).Select(entry => entry.LineRegex!).ToList();

        public List<Regex> TokenRegexesFor(string path) =>
            Entries.Where(entry => entry.TokenRegex is not null && entry.AppliesTo(path)).Select(entry => entry.TokenRegex!).ToList();
    }

    private static string FindRepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            var marker = Path.Combine(directory.FullName, ".git");
            if (Directory.Exists(marker) || File.Exists(marker))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException("No .git folder or file found above " + AppContext.BaseDirectory);
    }

    private static JsonDocument? ReadJson(string name)
    {
        var path = Path.Combine(RepoRoot.Value, RenameFolder, name);
        if (!File.Exists(path))
        {
            return null;
        }

        return JsonDocument.Parse(File.ReadAllText(path), new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
    }

    private static List<string> StringArray(JsonElement parent, string property)
    {
        var result = new List<string>();
        if (parent.ValueKind == JsonValueKind.Object && parent.TryGetProperty(property, out var array) && array.ValueKind == JsonValueKind.Array)
        {
            result.AddRange(array.EnumerateArray().Where(item => item.ValueKind == JsonValueKind.String).Select(item => item.GetString()!));
        }

        return result;
    }

    private static List<string> ReadStringList(string fileName, string property)
    {
        using var document = ReadJson(fileName);
        return document is null ? [] : StringArray(document.RootElement, property);
    }

    private static List<Rule> BuildRules(JsonElement stamp, JsonElement? legacy)
    {
        var currentWords = new HashSet<string>(StringComparer.Ordinal);
        if (stamp.TryGetProperty("slots", out var stampSlots) && stampSlots.ValueKind == JsonValueKind.Object)
        {
            foreach (var slot in stampSlots.EnumerateObject().Where(slot => slot.Value.ValueKind == JsonValueKind.String))
            {
                currentWords.Add(slot.Value.GetString()!);
            }
        }

        var slotWords = new HashSet<string>(StringArray(stamp, "legacyWords"), StringComparer.Ordinal);
        var families = new HashSet<string>(StringComparer.Ordinal);
        if (legacy is { } names)
        {
            if (names.TryGetProperty("slots", out var legacySlots) && legacySlots.ValueKind == JsonValueKind.Object)
            {
                foreach (var slot in legacySlots.EnumerateObject().Where(slot => slot.Value.ValueKind == JsonValueKind.Array))
                {
                    slotWords.UnionWith(slot.Value.EnumerateArray().Where(item => item.ValueKind == JsonValueKind.String).Select(item => item.GetString()!));
                }
            }

            families.UnionWith(StringArray(names, "family"));
        }

        if (stamp.TryGetProperty("family", out var currentFamily) && currentFamily.ValueKind == JsonValueKind.String)
        {
            families.Remove(currentFamily.GetString()!);
        }

        var rules = new List<Rule>();
        var bareWords = slotWords.Where(word => !currentWords.Contains(word)).OrderBy(word => word, StringComparer.Ordinal).ToList();
        foreach (var word in bareWords)
        {
            var lower = word.ToLowerInvariant();
            var upper = word.ToUpperInvariant();
            rules.Add(new Rule(word, new Regex(Regex.Escape(word) + "(?![a-z])", RegexOptions.CultureInvariant), word, true));
            rules.Add(new Rule(upper, new Regex("(?<![A-Z])" + Regex.Escape(upper) + "(?![A-Z])", RegexOptions.CultureInvariant), word, false));
            var quoted = "(?<=\")" + lower + "(?=\")|(?<=')" + lower + "(?=')|(?<=`)" + lower + "(?=`)";
            var pathLike = "(?<![A-Za-z0-9])" + Regex.Escape(lower) + "(?=[-_])|(?<=[-_/\\\\.@])" + Regex.Escape(lower) + "(?![A-Za-z0-9])|(?<![A-Za-z0-9])" + Regex.Escape(lower) + "(?=\\.[A-Za-z])";
            rules.Add(new Rule(lower, new Regex(pathLike + "|" + quoted, RegexOptions.CultureInvariant), word, false));
            var lowerCamel = char.ToLowerInvariant(word[0]) + word[1..];
            rules.Add(new Rule(lowerCamel, new Regex("(?<![A-Za-z0-9])" + Regex.Escape(lowerCamel) + "(?=[A-Z])", RegexOptions.CultureInvariant), word, true));
        }

        var compoundWords = slotWords.Union(currentWords).OrderBy(word => word, StringComparer.Ordinal).ToList();
        foreach (var family in families.OrderBy(family => family, StringComparer.Ordinal))
        {
            var familyLower = family.ToLowerInvariant();
            var familyUpper = family.ToUpperInvariant();
            var familyCamel = char.ToLowerInvariant(family[0]) + family[1..];
            foreach (var word in compoundWords)
            {
                var camelForm = familyCamel + word;
                rules.Add(new Rule(camelForm, new Regex("(?<![A-Za-z0-9])" + Regex.Escape(camelForm) + "(?![a-z])", RegexOptions.CultureInvariant), null, false));
                var lower = word.ToLowerInvariant();
                var upper = word.ToUpperInvariant();
                var forms = new[]
                {
                    family + "." + word,
                    family + word,
                    family + " " + word,
                    familyLower + "-" + lower,
                    familyLower + "_" + lower,
                    familyUpper + "_" + upper,
                    familyLower + "." + lower,
                    "@" + familyLower + "/" + lower,
                };
                foreach (var form in forms)
                {
                    var tail = form.Any(char.IsUpper) && form.All(character => !char.IsLower(character)) ? "(?![A-Z])" : "(?![a-z])";
                    rules.Add(new Rule(form, new Regex(Regex.Escape(form) + tail, RegexOptions.CultureInvariant), null, false));
                }
            }
        }

        var vendorIds = new HashSet<string>(StringComparer.Ordinal);
        if (stamp.TryGetProperty("identifierPrefix", out var vendorPrefixElement) && vendorPrefixElement.ValueKind == JsonValueKind.String && vendorPrefixElement.GetString() is { Length: > 0 } vendorPrefix)
        {
            foreach (var word in slotWords.Union(currentWords))
            {
                vendorIds.Add(vendorPrefix + "." + word.ToLowerInvariant());
            }
        }

        if (legacy is { } legacyDocument && legacyDocument.TryGetProperty("identifiers", out var legacyIds) && legacyIds.ValueKind == JsonValueKind.Object)
        {
            foreach (var entry in legacyIds.EnumerateObject().Where(entry => entry.Value.ValueKind == JsonValueKind.Array))
            {
                vendorIds.UnionWith(entry.Value.EnumerateArray().Where(item => item.ValueKind == JsonValueKind.String).Select(item => item.GetString()!));
            }
        }

        if (stamp.TryGetProperty("identifiers", out var currentIds) && currentIds.ValueKind == JsonValueKind.Object)
        {
            foreach (var entry in currentIds.EnumerateObject().Where(entry => entry.Value.ValueKind == JsonValueKind.String))
            {
                vendorIds.Remove(entry.Value.GetString()!);
            }
        }

        foreach (var vendorId in vendorIds.OrderBy(id => id, StringComparer.Ordinal))
        {
            rules.Add(new Rule(vendorId, new Regex("(?<![A-Za-z0-9_.-])" + Regex.Escape(vendorId) + "(?![A-Za-z0-9_-])", RegexOptions.CultureInvariant), null, false));
        }

        foreach (var retired in StringArray(stamp, "retired"))
        {
            foreach (var form in new[] { retired, retired.ToLowerInvariant(), retired.ToUpperInvariant() }.Distinct())
            {
                var retiredPattern = form == retired ? Regex.Escape(form) + "(?![a-z])" : "(?<![A-Za-z])" + Regex.Escape(form) + "(?![A-Za-z])";
                rules.Add(new Rule(form, new Regex(retiredPattern, RegexOptions.CultureInvariant), null, false));
            }
        }

        return rules;
    }

    private static List<(string Word, ConceptRules Rules)> ReadConceptEntries()
    {
        var result = new List<(string, ConceptRules)>();
        using var document = ReadJson(ConceptWordsFile);
        if (document is null || !document.RootElement.TryGetProperty("entries", out var entries) || entries.ValueKind != JsonValueKind.Array)
        {
            return result;
        }

        foreach (var entry in entries.EnumerateArray())
        {
            if (!entry.TryGetProperty("word", out var word) || word.ValueKind != JsonValueKind.String)
            {
                continue;
            }

            result.Add((
                word.GetString()!,
                new ConceptRules(
                    new HashSet<string>(StringArray(entry, "identifiers"), StringComparer.Ordinal),
                    StringArray(entry, "identifierPatterns").Select(pattern => new Regex(pattern, RegexOptions.CultureInvariant)).ToList(),
                    StringArray(entry, "phrases"),
                    StringArray(entry, "linePatterns").Select(pattern => new Regex(pattern, RegexOptions.CultureInvariant)).ToList())));
        }

        return result;
    }

    private static ConceptRules ConceptFor(List<(string Word, ConceptRules Rules)> entries, string word)
    {
        var matching = entries.Where(entry => string.Equals(entry.Word, word, StringComparison.OrdinalIgnoreCase)).Select(entry => entry.Rules).ToList();
        if (matching.Count == 0)
        {
            return EmptyConcept;
        }

        return new ConceptRules(
            new HashSet<string>(matching.SelectMany(rules => rules.Identifiers), StringComparer.Ordinal),
            matching.SelectMany(rules => rules.IdentifierPatterns).ToList(),
            matching.SelectMany(rules => rules.Phrases).ToList(),
            matching.SelectMany(rules => rules.LinePatterns).ToList());
    }

    private static KeepSet LoadKeep()
    {
        var entries = new List<KeepEntry>();
        var problems = new List<string>();
        using var document = ReadJson(KeepFile);
        if (document is null)
        {
            problems.Add("rename/keep.json is missing (copy templates/keep.json.example and review it once per repo)");
            return new KeepSet(entries, problems);
        }

        if (!document.RootElement.TryGetProperty("keep", out var keep) || keep.ValueKind != JsonValueKind.Array)
        {
            problems.Add("property 'keep' (array) is missing");
            return new KeepSet(entries, problems);
        }

        var ids = new HashSet<string>(StringComparer.Ordinal);
        var position = 0;
        foreach (var item in keep.EnumerateArray())
        {
            position++;
            var id = TextOf(item, "id");
            var label = string.IsNullOrWhiteSpace(id) ? "entry #" + position : "entry '" + id + "'";
            if (string.IsNullOrWhiteSpace(id))
            {
                problems.Add(label + ": id is missing or empty");
            }
            else if (!ids.Add(id))
            {
                problems.Add(label + ": duplicate id");
            }

            var reason = TextOf(item, "reason");
            if (string.IsNullOrWhiteSpace(reason))
            {
                problems.Add(label + ": reason is missing or empty");
            }

            var paths = StringArray(item, "paths");
            var lineText = TextOf(item, "lineRegex");
            var tokenText = TextOf(item, "tokenRegex");
            if (paths.Count == 0 && lineText is null && tokenText is null)
            {
                problems.Add(label + ": needs at least one of paths, lineRegex, tokenRegex");
            }

            var lineRegex = TryCompile(lineText, label + ": lineRegex", problems);
            var tokenRegex = TryCompile(tokenText, label + ": tokenRegex", problems);
            entries.Add(new KeepEntry(id ?? string.Empty, reason ?? string.Empty, paths.Select(GlobToRegex).ToList(), lineRegex, tokenRegex));
        }

        return new KeepSet(entries, problems);
    }

    private static string? TextOf(JsonElement element, string property) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static Regex? TryCompile(string? pattern, string label, List<string> problems)
    {
        if (pattern is null)
        {
            return null;
        }

        try
        {
            return new Regex(pattern, RegexOptions.CultureInvariant);
        }
        catch (ArgumentException exception)
        {
            problems.Add(label + " does not compile: " + exception.Message);
            return null;
        }
    }

    private static Regex GlobToRegex(string glob)
    {
        var builder = new StringBuilder("^");
        for (var index = 0; index < glob.Length; index++)
        {
            var character = glob[index];
            if (character == '*')
            {
                if (index + 1 < glob.Length && glob[index + 1] == '*')
                {
                    index++;
                    if (index + 1 < glob.Length && glob[index + 1] == '/')
                    {
                        index++;
                        builder.Append("(?:.*/)?");
                    }
                    else
                    {
                        builder.Append(".*");
                    }
                }
                else
                {
                    builder.Append("[^/]*");
                }
            }
            else if (character == '?')
            {
                builder.Append("[^/]");
            }
            else
            {
                builder.Append(Regex.Escape(character.ToString()));
            }
        }

        builder.Append('$');
        return new Regex(builder.ToString(), RegexOptions.CultureInvariant);
    }

    private static List<string> ListRepoFiles()
    {
        var root = RepoRoot.Value;
        return Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories)
            .Select(path => Path.GetRelativePath(root, path).Replace('\\', '/'))
            .ToList();
    }
    private static List<string> ListScannedFiles()
    {
        var result = new List<string>();
        foreach (var relative in ListRepoFiles())
        {
            var segments = relative.Split('/');
            if (relative.StartsWith(RenameFolder + "/", StringComparison.Ordinal)
                || segments.Any(segment => SkippedFolders.Contains(segment, StringComparer.OrdinalIgnoreCase))
                || SkippedFileNames.Contains(segments[^1], StringComparer.OrdinalIgnoreCase)
                || segments[^1].EndsWith(".lock", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var full = Path.Combine(RepoRoot.Value, relative);
            if (!File.Exists(full))
            {
                continue;
            }

            var info = new FileInfo(full);
            if (info.Length > MaxFileBytes || IsBinary(full))
            {
                continue;
            }

            result.Add(relative);
        }

        return result;
    }

    private static bool IsBinary(string path)
    {
        using var stream = File.OpenRead(path);
        var buffer = new byte[BinaryProbeBytes];
        var read = stream.Read(buffer, 0, buffer.Length);
        return buffer.AsSpan(0, read).Contains((byte)0);
    }

    private static string MaskLiterals(string line, IEnumerable<string> literals)
    {
        var characters = line.ToCharArray();
        foreach (var literal in literals.Where(literal => literal.Length > 0))
        {
            var start = 0;
            while ((start = line.IndexOf(literal, start, StringComparison.Ordinal)) >= 0)
            {
                Array.Fill(characters, ' ', start, literal.Length);
                start += literal.Length;
            }
        }

        return new string(characters);
    }

    private static string MaskRegexes(string line, IEnumerable<Regex> regexes)
    {
        var characters = line.ToCharArray();
        foreach (var regex in regexes)
        {
            foreach (Match match in regex.Matches(line))
            {
                if (match.Length > 0)
                {
                    Array.Fill(characters, ' ', match.Index, match.Length);
                }
            }
        }

        return new string(characters);
    }

    private static string EnclosingIdentifier(string line, int index, int length)
    {
        var start = index;
        while (start > 0 && IsIdentifierCharacter(line[start - 1]))
        {
            start--;
        }

        var end = index + length;
        while (end < line.Length && IsIdentifierCharacter(line[end]))
        {
            end++;
        }

        return line.Substring(start, end - start);
    }

    private static bool IsIdentifierCharacter(char character) => char.IsAsciiLetterOrDigit(character) || character == '_';

    private static string Describe(string path, int line, string token, string text)
    {
        var excerpt = text.Trim();
        if (excerpt.Length > MaxLineExcerpt)
        {
            excerpt = excerpt[..MaxLineExcerpt] + "...";
        }

        return path + ":" + line + "  [" + token + "]  " + excerpt;
    }

    private static void FailWithList(string message, List<string> entries)
    {
        if (entries.Count == 0)
        {
            return;
        }

        var shown = entries.Take(MaxReportedLines).ToList();
        var more = entries.Count > shown.Count ? Environment.NewLine + "... and " + (entries.Count - shown.Count) + " more" : string.Empty;
        Assert.Fail(message + Environment.NewLine + string.Join(Environment.NewLine, shown) + more);
    }
}

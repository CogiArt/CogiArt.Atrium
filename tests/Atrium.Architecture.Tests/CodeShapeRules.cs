// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Text.RegularExpressions;

namespace Atrium.Architecture.Tests;

/// <summary>
/// Source rules of <see cref="CodeShapeGuardTests"/>: the top-level types a file declares, the lines holding a numeric literal other
/// than 0 and 1 outside a <c>const</c>, <c>static readonly</c> or the argument list of an attribute (enum files skipped), whether a file
/// declares a block namespace (whose indented types the type scan would miss), and the lines holding a comment
/// other than the header on line 1 and XML documentation. Strings, characters and comments are blanked first, keeping line breaks.
/// </summary>
internal static partial class CodeShapeRules
{
    private const char Blank = ' ';
    private const char LineBreak = '\n';
    private const string NameGroup = "name";
    private const string LineCommentGroup = "line";
    private const string BlockCommentGroup = "block";
    private const string XmlDocPrefix = "///";
    private const int HeaderLine = 1;
    private const string GenericOpen = "{";
    private const string Zero = "0";
    private const string One = "1";

    internal static IReadOnlyList<string> TopLevelTypeNames(string source) =>
        TopLevelType().Matches(Blanked(source)).Select(match => match.Groups[NameGroup].Value).ToList();

    internal static bool MatchesFileName(string fileName, string typeName)
    {
        var baseName = Path.GetFileNameWithoutExtension(fileName);
        var genericStart = baseName.IndexOf(GenericOpen, StringComparison.Ordinal);
        return string.Equals(genericStart < 0 ? baseName : baseName[..genericStart], typeName, StringComparison.Ordinal);
    }

    internal static IReadOnlyList<int> MagicNumberLines(string source)
    {
        var code = Blanked(source);
        if (EnumDeclaration().IsMatch(code))
        {
            return [];
        }

        var exempt = ExemptRanges(code, ConstantKeyword(), ';')
            .Concat(ExemptRanges(code, AttributeStart(), ']').SelectMany(range => ParenthesizedRanges(code, range)))
            .ToList();
        return NumericLiteral().Matches(code)
            .Where(match => !IsZeroOrOne(match.Value) && !exempt.Any(range => match.Index >= range.Start && match.Index < range.End))
            .Select(match => LineOf(code, match.Index))
            .Distinct()
            .ToList();
    }

    internal static bool UsesBlockNamespace(string source) => BlockNamespace().IsMatch(Blanked(source));

    internal static IReadOnlyList<int> CommentLines(string source) =>
        NonCode().Matches(source)
            .Where(match => match.Groups[BlockCommentGroup].Success
                || (match.Groups[LineCommentGroup].Success && !match.Value.StartsWith(XmlDocPrefix, StringComparison.Ordinal)))
            .Select(match => LineOf(source, match.Index))
            .Where(line => line != HeaderLine)
            .Distinct()
            .ToList();

    private static int LineOf(string text, int index) => 1 + text.Take(index).Count(character => character == LineBreak);

    private static string Blanked(string source) =>
        NonCode().Replace(source, match => new string(match.Value.Select(character => character == LineBreak ? LineBreak : Blank).ToArray()));

    private static List<(int Start, int End)> ExemptRanges(string code, Regex start, char terminator)
    {
        var ranges = new List<(int, int)>();
        foreach (Match declaration in start.Matches(code))
        {
            var depth = 0;
            var end = declaration.Index + declaration.Length;
            while (end < code.Length)
            {
                var character = code[end];
                if (character == terminator && depth <= 0)
                {
                    break;
                }

                depth += character is '(' or '[' or '{' ? 1 : character is ')' or ']' or '}' ? -1 : 0;
                end++;
            }

            ranges.Add((declaration.Index, end));
        }

        return ranges;
    }

    private static IEnumerable<(int Start, int End)> ParenthesizedRanges(string code, (int Start, int End) attribute)
    {
        var depth = 0;
        var start = 0;
        for (var index = attribute.Start; index < attribute.End; index++)
        {
            if (code[index] == '(' && depth++ == 0)
            {
                start = index;
            }
            else if (code[index] == ')' && --depth == 0)
            {
                yield return (start, index);
            }
        }
    }

    private static bool IsZeroOrOne(string literal)
    {
        var digits = literal.Replace("_", string.Empty, StringComparison.Ordinal);
        if (digits.Length > 2 && digits[0] == '0' && digits[1] is 'x' or 'X' or 'b' or 'B')
        {
            return digits[2..].TrimEnd('u', 'U', 'l', 'L').TrimStart('0') is "" or One;
        }

        return digits.TrimEnd('u', 'U', 'l', 'L', 'f', 'F', 'd', 'D', 'm', 'M') is Zero or One;
    }

    [GeneratedRegex("""
        (?<raw>\$*(?<quotes>"{3,})[\s\S]*?\k<quotes>)
        |(?<verbatim>(?:\$@|@\$|@)"(?:[^"]|"")*")
        |(?<string>\$?"(?:[^"\\\n]|\\.)*")
        |(?<char>'(?:[^'\\\n]|\\.)')
        |(?<line>//[^\n]*)
        |(?<block>/\*[\s\S]*?\*/)
        """, RegexOptions.IgnorePatternWhitespace)]
    private static partial Regex NonCode();

    [GeneratedRegex(@"^(?:public |internal |file )?(?:sealed |static |abstract |partial |readonly |unsafe )*(?:class|interface|record(?:\s+(?:struct|class))?|struct|enum)\s+(?<name>\w+)", RegexOptions.Multiline)]
    private static partial Regex TopLevelType();

    [GeneratedRegex(@"^(?:public |internal |file )?(?:sealed |static |abstract |partial |readonly )*enum\s+\w+", RegexOptions.Multiline)]
    private static partial Regex EnumDeclaration();

    [GeneratedRegex(@"^[ \t]*namespace\s+[\w.]+\s*\{", RegexOptions.Multiline)]
    private static partial Regex BlockNamespace();

    [GeneratedRegex(@"\bconst\b|\bstatic\s+readonly\b")]
    private static partial Regex ConstantKeyword();

    [GeneratedRegex(@"^[ \t]*\[(?=[ \t]*[A-Za-z_][\w.]*[ \t]*[(\],:])", RegexOptions.Multiline)]
    private static partial Regex AttributeStart();

    [GeneratedRegex(@"(?<!\w)(?<!\d\.)(?:0[xX][0-9A-Fa-f_]+|0[bB][01_]+|\d[\d_]*(?:\.\d+)?(?:[eE][+-]?\d+)?)(?:[uU][lL]?|[lL][uU]?|[fFdDmM])?(?!\w)(?!\.\d)")]
    private static partial Regex NumericLiteral();
}

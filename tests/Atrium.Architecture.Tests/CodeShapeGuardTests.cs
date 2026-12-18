// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Shouldly;

namespace Atrium.Architecture.Tests;

[TestFixture]
public class CodeShapeGuardTests
{
    [Test]
    public void Every_source_file_declares_one_top_level_type_named_like_the_file()
    {
        var offenders = RepositoryPaths.AllSourceFiles()
            .Where(path =>
            {
                var names = CodeShapeRules.TopLevelTypeNames(File.ReadAllText(path));
                return names.Count > 1 || (names.Count == 1 && !CodeShapeRules.MatchesFileName(path, names[0]));
            })
            .Select(RepositoryPaths.Relative)
            .ToList();

        offenders.ShouldBeEmpty();
    }

    [Test]
    public void Source_has_no_magic_numbers()
    {
        var offenders = RepositoryPaths.ProductSourceFiles()
            .SelectMany(path => CodeShapeRules.MagicNumberLines(File.ReadAllText(path))
                .Select(line => $"{RepositoryPaths.Relative(path)}:{line}"))
            .ToList();

        offenders.ShouldBeEmpty();
    }

    [Test]
    public void Source_has_no_comments_except_xml_doc_and_header()
    {
        var offenders = RepositoryPaths.ProductSourceFiles()
            .SelectMany(path => CodeShapeRules.CommentLines(File.ReadAllText(path))
                .Select(line => $"{RepositoryPaths.Relative(path)}:{line}"))
            .ToList();

        offenders.ShouldBeEmpty();
    }

    [Test]
    public void Two_top_level_types_are_both_reported()
    {
        const string source = "namespace A;\n\npublic sealed class First\n{\n}\n\ninternal record Second(int Value);\n";

        CodeShapeRules.TopLevelTypeNames(source).ShouldBe(["First", "Second"]);
    }

    [Test]
    public void Literal_in_a_method_is_a_magic_number()
    {
        const string source = "public static class A\n{\n    public static int B() => 42;\n}\n";

        CodeShapeRules.MagicNumberLines(source).ShouldBe([3]);
    }

    [TestCase("public static class A\n{\n    private const int B = 42;\n}\n")]
    [TestCase("public static class A\n{\n    private static readonly int[] B = [42, 43];\n}\n")]
    [TestCase("public static class A\n{\n    [Range(5, 10)]\n    public static int B() => 0;\n}\n")]
    [TestCase("public enum A\n{\n    B = 42,\n}\n")]
    [TestCase("public static class A\n{\n    public static int B() => -1 + 0 + 1;\n}\n")]
    [TestCase("public static class A\n{\n    public static string B() => \"port 5580\";\n}\n")]
    public void Exempt_literals_are_not_magic_numbers(string source)
    {
        CodeShapeRules.MagicNumberLines(source).ShouldBeEmpty();
    }

    [Test]
    public void Generic_type_matches_its_braced_file_name()
    {
        CodeShapeRules.MatchesFileName("Result{T}.cs", "Result").ShouldBeTrue();
        CodeShapeRules.MatchesFileName("Result.cs", "Other").ShouldBeFalse();
    }

    [Test]
    public void Source_files_are_found()
    {
        RepositoryPaths.ProductSourceFiles().ShouldNotBeEmpty();
        RepositoryPaths.AllSourceFiles().Count().ShouldBeGreaterThan(RepositoryPaths.ProductSourceFiles().Count());
    }

    [Test]
    public void Comment_after_interpolated_string_with_escaped_quote_is_reported()
    {
        const string source = "// header\n\npublic static class A\n{\n    private static string B(int x) => $\"say \\\"{x}\\\" now\"; // trailing\n}\n";

        CodeShapeRules.CommentLines(source).ShouldBe([5]);
    }

    [Test]
    public void Comment_after_raw_interpolated_string_is_reported()
    {
        const string source = "// header\n\npublic static class A\n{\n    private static string B(int x) => $\"\"\"a \"quoted\" {x}\"\"\"; // trailing\n}\n";

        CodeShapeRules.CommentLines(source).ShouldBe([5]);
    }

    [TestCase("    private static string B(int x) => $\"a \\\" // not a comment {x}\";\n")]
    [TestCase("    private static string B(int x) => $\"\"\"a \" // not a comment {x}\"\"\";\n")]
    [TestCase("    private static string B(int x) => $$\"\"\"a {{x}} // not a comment\"\"\";\n")]
    [TestCase("    private static string B() => @\"C:\\x\"\" // not a comment\";\n")]
    public void Slashes_inside_interpolated_raw_and_verbatim_strings_are_not_comments(string member)
    {
        var source = "// header\n\npublic static class A\n{\n" + member + "}\n";

        CodeShapeRules.CommentLines(source).ShouldBeEmpty();
    }

    [Test]
    public void Line_comment_is_reported()
    {
        const string source = "// header\n\npublic static class A\n{\n    // explains\n    public static int B() => 0; // trailing\n}\n";

        CodeShapeRules.CommentLines(source).ShouldBe([5, 6]);
    }

    [Test]
    public void Block_comment_is_reported()
    {
        const string source = "// header\n\npublic static class A\n{\n    /* explains */\n}\n";

        CodeShapeRules.CommentLines(source).ShouldBe([5]);
    }

    [Test]
    public void Xml_doc_header_and_urls_in_strings_are_not_comments()
    {
        const string source = "// header\n\n/// <summary>Doc.</summary>\npublic static class A\n{\n    private const string Url = \"http://127.0.0.1/\";\n}\n";

        CodeShapeRules.CommentLines(source).ShouldBeEmpty();
    }

    [Test]
    public void Literal_in_a_collection_line_that_looks_like_an_attribute_is_a_magic_number()
    {
        const string source = "public static class A\n{\n    public static int[] B() =>\n    [Foo, 42];\n    private const int Foo = 7;\n}\n";

        CodeShapeRules.MagicNumberLines(source).ShouldBe([4]);
    }

    [Test]
    public void Literal_in_an_attribute_argument_list_is_exempt()
    {
        const string source = "public static class A\n{\n    [Test, Timeout(42)]\n    public static void B() { }\n}\n";

        CodeShapeRules.MagicNumberLines(source).ShouldBeEmpty();
    }

    [Test]
    public void Block_namespace_is_reported()
    {
        const string source = "namespace A\n{\n    public sealed class First\n    {\n    }\n}\n";

        CodeShapeRules.UsesBlockNamespace(source).ShouldBeTrue();
        CodeShapeRules.UsesBlockNamespace("namespace A;\n\npublic sealed class First\n{\n}\n").ShouldBeFalse();
    }

    [Test]
    public void Every_source_file_uses_a_file_scoped_namespace()
    {
        var offenders = RepositoryPaths.AllSourceFiles()
            .Where(path => CodeShapeRules.UsesBlockNamespace(File.ReadAllText(path)))
            .Select(RepositoryPaths.Relative)
            .ToList();

        offenders.ShouldBeEmpty();
    }
}

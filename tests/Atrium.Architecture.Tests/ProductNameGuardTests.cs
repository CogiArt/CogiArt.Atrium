// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Shouldly;

namespace Atrium.Architecture.Tests;

[TestFixture]
public class ProductNameGuardTests
{
    [Test]
    public void No_name_contains_Klacks()
    {
        var offenders = RepositoryPaths.ProductSourceFiles()
            .Select(path => (Path: RepositoryPaths.Relative(path), Content: File.ReadAllText(path)))
            .Where(file => ProductNameRule.Offends(file.Path, file.Content))
            .Select(file => file.Path)
            .ToList();

        offenders.ShouldBeEmpty();
    }

    [TestCase("src/Atrium.Tool/Ports/KlacksPortProbe.cs", "public sealed class KlacksPortProbe;")]
    [TestCase("src/Atrium.Tool/Ports/PortProbe.cs", "namespace Klacks.Probe;")]
    [TestCase("src/Atrium.Tool/Ports/PortProbe.cs", "private const string Name = \"klacks-db\";")]
    public void Klacks_in_a_path_or_in_source_is_reported(string path, string content)
    {
        ProductNameRule.Offends(path, content).ShouldBeTrue();
    }

    [TestCase("src/Atrium.Tool/Speech/Probe.cs", "const string Exe = \"Klacks.Stt.exe\";")]
    [TestCase("src/Atrium.Tool/Speech/Probe.cs", "const string Image = \"ghcr.io/x/klacks-stt\";")]
    public void The_speech_service_name_is_allowed_anywhere(string path, string content)
    {
        ProductNameRule.Offends(path, content).ShouldBeFalse();
    }

    [Test]
    public void The_forbidden_whole_words_are_read_from_the_rename_files()
    {
        ForbiddenWholeWords.All.Count.ShouldBeGreaterThanOrEqualTo(2);
    }

    [TestCase("class {0};")]
    [TestCase("// the {0} app")]
    [TestCase("var {1} = 1;")]
    [TestCase("{2}")]
    public void A_forbidden_whole_word_is_reported_in_every_case(string template)
    {
        foreach (var word in ForbiddenWholeWords.All)
        {
            var content = string.Format(System.Globalization.CultureInfo.InvariantCulture, template, word, word.ToLowerInvariant(), word.ToUpperInvariant());
            ProductNameRule.Offends("src/Atrium.Tool/Probe.cs", content).ShouldBeTrue(content);
        }
    }

    [Test]
    public void A_forbidden_word_inside_another_word_is_not_reported()
    {
        foreach (var word in ForbiddenWholeWords.All)
        {
            ProductNameRule.Offends("src/Atrium.Tool/Probe.cs", "x" + word + "s and " + word + "ing").ShouldBeFalse();
        }
    }
    [Test]
    public void Foreign_service_names_file_is_allowlisted()
    {
        ProductNameRule.Offends(ProductNameRule.ForeignServiceNamesPath, "public const string Postgres = \"KlacksPostgres\";")
            .ShouldBeFalse();
    }
}

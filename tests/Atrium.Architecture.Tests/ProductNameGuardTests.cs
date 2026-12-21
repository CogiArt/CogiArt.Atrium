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
    [TestCase("src/Atrium.Tool/Ports/PortProbe.cs", "namespace CogiArt.Atrium;")]
    [TestCase("src/Atrium.Tool/Ports/PortProbe.cs", "private const string Name = \"klacks-db\";")]
    public void Klacks_in_a_path_or_in_source_is_reported(string path, string content)
    {
        ProductNameRule.Offends(path, content).ShouldBeTrue();
    }

    [Test]
    public void Foreign_service_names_file_is_allowlisted()
    {
        ProductNameRule.Offends(ProductNameRule.ForeignServiceNamesPath, "public const string Postgres = \"KlacksPostgres\";")
            .ShouldBeFalse();
    }
}

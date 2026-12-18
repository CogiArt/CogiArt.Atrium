// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Localization;
using Shouldly;

namespace Atrium.Tool.Tests.Localization;

[TestFixture]
public class DisplayNameTableTests
{
    [Test]
    public void Display_names_table_has_de_en_fr_it_for_both_services()
    {
        var table = DisplayNameTable.Load();

        table.For("de").ShouldBe(table.For("de"));
        table.For("de").Postgres.ShouldBe("Atrium Datenbank");
        table.For("de").Speech.ShouldBe("Atrium Sprache");
        table.For("en").Postgres.ShouldBe("Atrium Database");
        table.For("en").Speech.ShouldBe("Atrium Speech");
        table.For("fr").Postgres.ShouldBe("Atrium Base de données");
        table.For("fr").Speech.ShouldBe("Atrium Parole");
        table.For("it").Postgres.ShouldBe("Atrium Banca dati");
        table.For("it").Speech.ShouldBe("Atrium Voce");
        foreach (var language in new[] { "de", "en", "fr", "it" })
        {
            table.For(language).PostgresDescription.ShouldNotBeNullOrWhiteSpace();
            table.For(language).SpeechDescription.ShouldNotBeNullOrWhiteSpace();
        }
    }

    [TestCase("de-CH", "Atrium Datenbank")]
    [TestCase("DE", "Atrium Datenbank")]
    [TestCase("1031", "Atrium Datenbank")]
    [TestCase("2055", "Atrium Datenbank")]
    [TestCase("1036", "Atrium Base de données")]
    [TestCase("4108", "Atrium Base de données")]
    [TestCase("1040", "Atrium Banca dati")]
    [TestCase("2064", "Atrium Banca dati")]
    [TestCase("1033", "Atrium Database")]
    [TestCase("it_IT", "Atrium Banca dati")]
    public void Language_tags_and_lcids_are_understood(string language, string expected)
    {
        DisplayNameTable.Load().For(language).Postgres.ShouldBe(expected);
    }

    [TestCase(null)]
    [TestCase("")]
    [TestCase("ja")]
    [TestCase("1041")]
    [TestCase("xx-YY")]
    [TestCase("99999999999")]
    public void Unknown_language_falls_back_to_en(string? language)
    {
        DisplayNameTable.Load().For(language).Postgres.ShouldBe("Atrium Database");
    }
}

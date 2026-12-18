// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Payload;
using Shouldly;

namespace Atrium.Tool.Tests.Payload;

[TestFixture]
public class PostgresPinsTests
{
    private const string X64Sha256 = "bc397f1e58f018e364262074c2e9d960f6169e7436892dbe6e73313d1bb201ff";
    private const string Arm64Sha256 = "ea24e3970da4eeb5f4fc79aada42ea8a6a2ed9bbbdca0a0d97d2591fe7f7d4de";

    private static PostgresPins Load() =>
        PostgresPins.Parse(File.ReadAllText(Path.Combine(TestContext.CurrentContext.TestDirectory, "pins", "postgres.json")));

    [Test]
    public void Pins_file_parses_and_has_both_windows_rids()
    {
        var pins = Load();

        pins.Major.ShouldBe(19);
        pins.Version.ShouldBe("19.0");
        pins.For("win-x64").Root.ShouldBe("pgsql");
        pins.For("win-arm64").Root.ShouldBe(string.Empty);
        pins.For("win-x64").Url.ShouldStartWith("https://");
        pins.For("win-arm64").Url.ShouldStartWith("https://");
    }

    [Test]
    public void Pins_match_known_digests()
    {
        var pins = Load();

        pins.For("win-x64").Sha256.ShouldBe(X64Sha256);
        pins.For("win-arm64").Sha256.ShouldBe(Arm64Sha256);
    }

    [Test]
    public void Unknown_rid_is_refused()
    {
        Should.Throw<ArgumentException>(() => Load().For("linux-x64"));
    }
}

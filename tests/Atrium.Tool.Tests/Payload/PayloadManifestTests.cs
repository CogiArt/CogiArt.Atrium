// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Payload;
using Shouldly;

namespace Atrium.Tool.Tests.Payload;

[TestFixture]
public class PayloadManifestTests
{
    private const string Sample = """
        {
          "atriumVersion": "1.0.0",
          "rid": "win-x64",
          "postgres": { "major": 19, "version": "19.0", "sha256": "bc397f1e58f018e364262074c2e9d960f6169e7436892dbe6e73313d1bb201ff" },
          "files": [ { "path": "tool/atrium.exe", "sha256": "0000000000000000000000000000000000000000000000000000000000000000" } ]
        }
        """;

    [Test]
    public void Manifest_parses_without_stt()
    {
        var manifest = PayloadManifest.Parse(Sample);

        manifest.AtriumVersion.ShouldBe("1.0.0");
        manifest.Rid.ShouldBe("win-x64");
        manifest.Postgres.Major.ShouldBe(19);
        manifest.Stt.ShouldBeNull();
        manifest.Files.ShouldHaveSingleItem().Path.ShouldBe("tool/atrium.exe");
    }

    [Test]
    public void Manifest_with_unknown_property_is_refused()
    {
        Should.Throw<System.Text.Json.JsonException>(() => PayloadManifest.Parse(Sample.Replace("\"rid\"", "\"extra\": 1, \"rid\"")));
    }
}

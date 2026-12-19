// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Text.Json;
using System.Text.RegularExpressions;
using Atrium.Tool.Constants;
using Atrium.Tool.Payload;
using Shouldly;

namespace Atrium.Tool.Tests.Payload;

[TestFixture]
public class SttPinTests
{
    private static JsonElement Load() =>
        JsonDocument.Parse(File.ReadAllText(Path.Combine(TestContext.CurrentContext.TestDirectory, "pins", "stt.json"))).RootElement;

    [Test]
    public void Stt_pin_is_at_least_floor()
    {
        var version = PayloadVersion.Parse(Load().GetProperty("version").GetString()!);

        version.ShouldBeGreaterThanOrEqualTo(PayloadVersion.Parse(AtriumDefaults.SttFloorVersion));
    }

    [Test]
    public void Stt_pin_names_a_full_commit_and_the_stt_repository()
    {
        var pin = Load();

        Regex.IsMatch(pin.GetProperty("commit").GetString()!, "^[0-9a-f]{40}$").ShouldBeTrue();
        pin.GetProperty("repository").GetString().ShouldBe("https://github.com/HeribertG/Klacks.Stt.git");
    }
}

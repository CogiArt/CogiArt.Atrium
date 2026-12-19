// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Constants;
using Atrium.Tool.Ports;
using Shouldly;

namespace Atrium.Tool.Tests.Ports;

[TestFixture]
public class PortOwnerTests
{
    private const string ProgramBase = @"C:\Program Files\Atrium";

    [Test]
    public void Postgres_of_the_atrium_program_folder_is_the_atrium_service()
    {
        Owner(new Dictionary<int, string?> { [10] = @"C:\Program Files\Atrium\versions\1.0.0\pgsql\bin\postgres.exe" })
            .ShouldBe(AtriumNames.PostgresService);
    }

    [TestCase(@"C:\Program Files\Klacks\stt\Klacks.Stt.exe", "Klacks.Stt.exe")]
    [TestCase(@"C:\Program Files\PostgreSQL\19\bin\postgres.exe", "postgres.exe")]
    [TestCase(@"C:\Program Files\AtriumEvil\postgres.exe", "postgres.exe")]
    [TestCase(@"C:\Program Files\Atrium\versions\1.0.0\tool\squatter.exe", "squatter.exe")]
    public void Any_other_listener_is_named_by_its_file(string image, string expected)
    {
        Owner(new Dictionary<int, string?> { [10] = image }).ShouldBe(expected);
    }

    [Test]
    public void Unreadable_image_is_unknown()
    {
        Owner(new Dictionary<int, string?> { [10] = null }).ShouldBe("process 10");
    }

    [Test]
    public void No_listener_is_null()
    {
        Owner([]).ShouldBeNull();
    }

    [Test]
    public void A_foreign_listener_beside_ours_wins()
    {
        Owner(new Dictionary<int, string?>
        {
            [10] = @"C:\Program Files\Atrium\versions\1.0.0\pgsql\bin\postgres.exe",
            [11] = @"C:\tools\squatter.exe",
        }).ShouldBe("squatter.exe");
    }

    private static string? Owner(Dictionary<int, string?> images) =>
        new PortOwner(_ => [.. images.Keys], pid => images[pid], ProgramBase).Of(5580);

    [Test]
    public void Speech_executable_of_the_atrium_program_folder_is_the_speech_service()
    {
        Owner(new Dictionary<int, string?> { [11] = @"C:\Program Files\Atrium\versions\1.0.0\stt\Klacks.Stt.exe" })
            .ShouldBe(AtriumNames.SpeechService);
    }

    [Test]
    public void Postgres_and_speech_on_one_port_are_not_an_atrium_service()
    {
        Owner(new Dictionary<int, string?>
        {
            [10] = @"C:\Program Files\Atrium\versions\1.0.0\pgsql\bin\postgres.exe",
            [11] = @"C:\Program Files\Atrium\versions\1.0.0\stt\Klacks.Stt.exe",
        }).ShouldBe("Klacks.Stt.exe");
    }
}

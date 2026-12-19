// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Text.Json.Nodes;
using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Payload;
using Shouldly;

namespace Atrium.Tool.Tests.Payload;

[TestFixture]
public class PayloadVerifierTests
{
    private string _root = null!;

    [SetUp]
    public void SetUp()
    {
        _root = Directory.CreateTempSubdirectory().FullName;
        FakePayload.Create(_root);
    }

    [TearDown]
    public void TearDown() => Directory.Delete(_root, true);

    [Test]
    public void Valid_payload_returns_manifest()
    {
        var manifest = PayloadVerifier.Verify(_root, "win-x64");

        manifest.Rid.ShouldBe("win-x64");
        manifest.Files.Count.ShouldBe(5);
    }

    [Test]
    public void Hash_mismatch_exits_1()
    {
        File.AppendAllText(Path.Combine(_root, "pgsql", "share", "postgres.bki"), "tampered");

        ShouldFail().Message.ShouldContain("pgsql/share/postgres.bki");
    }

    [Test]
    public void Truncated_file_exits_1()
    {
        var exe = Path.Combine(_root, "tool", "atrium.exe");
        File.WriteAllBytes(exe, File.ReadAllBytes(exe)[..10]);

        ShouldFail();
    }

    [Test]
    public void Missing_file_exits_1()
    {
        File.Delete(Path.Combine(_root, "pgsql", "share", "postgres.bki"));

        ShouldFail().Message.ShouldContain("pgsql/share/postgres.bki");
    }

    [Test]
    public void Extra_unlisted_executable_exits_1()
    {
        FakePayload.WritePe(Path.Combine(_root, "pgsql", "bin", "extra.dll"), FakePayload.X64);

        ShouldFail().Message.ShouldContain("pgsql/bin/extra.dll");
    }

    [Test]
    public void Extra_unlisted_data_file_exits_1()
    {
        File.WriteAllText(Path.Combine(_root, "pgsql", "share", "extra.sql"), "select 1;");

        ShouldFail();
    }

    [Test]
    public void Wrong_rid_exits_1()
    {
        Should.Throw<AtriumToolException>(() => PayloadVerifier.Verify(_root, "win-arm64")).Code.ShouldBe(AtriumExitCode.Error);
    }

    [Test]
    public void Binary_of_another_machine_exits_1_even_when_listed()
    {
        FakePayload.WritePe(Path.Combine(_root, "pgsql", "bin", "postgres.exe"), FakePayload.Arm64);
        FakePayload.WriteManifest(_root, "win-x64");

        ShouldFail().Message.ShouldContain("pgsql/bin/postgres.exe");
    }

    [Test]
    public void Managed_any_cpu_binary_passes_on_arm64()
    {
        Directory.Delete(_root, true);
        Directory.CreateDirectory(_root);
        FakePayload.Create(_root, "win-arm64", FakePayload.Arm64);

        PayloadVerifier.Verify(_root, "win-arm64").Rid.ShouldBe("win-arm64");
    }

    [TestCase("../outside.txt")]
    [TestCase("/etc/passwd")]
    [TestCase("C:/Windows/win.ini")]
    [TestCase("tool/../../outside.txt")]
    [TestCase("tool\\atrium.exe")]
    public void Listed_path_outside_the_payload_exits_1(string path)
    {
        var manifest = JsonNode.Parse(File.ReadAllText(Path.Combine(_root, "payload.json")))!;
        manifest["files"]!.AsArray().Add(new JsonObject { ["path"] = path, ["sha256"] = new string('0', 64) });
        File.WriteAllText(Path.Combine(_root, "payload.json"), manifest.ToJsonString());

        ShouldFail();
    }

    [Test]
    public void Missing_manifest_exits_1()
    {
        File.Delete(Path.Combine(_root, "payload.json"));

        ShouldFail();
    }

    [Test]
    public void Corrupt_manifest_exits_1()
    {
        File.WriteAllText(Path.Combine(_root, "payload.json"), "{ \"rid\": ");

        ShouldFail();
    }

    [Test]
    public void Junction_inside_the_payload_exits_1()
    {
        var target = Directory.CreateTempSubdirectory().FullName;
        var link = Path.Combine(_root, "pgsql", "linked");
        try
        {
            try
            {
                Directory.CreateSymbolicLink(link, target);
            }
            catch (Exception failure) when (failure is UnauthorizedAccessException or IOException)
            {
                Assert.Ignore("This account may not create symbolic links.");
            }

            ShouldFail();
        }
        finally
        {
            if (Directory.Exists(link))
            {
                Directory.Delete(link);
            }

            Directory.Delete(target, true);
        }
    }

    private AtriumToolException ShouldFail()
    {
        var failure = Should.Throw<AtriumToolException>(() => PayloadVerifier.Verify(_root, "win-x64"));
        failure.Code.ShouldBe(AtriumExitCode.Error);
        return failure;
    }

    private const string PinnedCommit = "ac5a35205262116bbb9b1b686224e0b7fe433b68";

    private void WriteStt(string version, string commit, bool withExe = true)
    {
        if (withExe)
        {
            FakePayload.WritePe(Path.Combine(_root, "stt", "Klacks.Stt.exe"), FakePayload.X64);
        }

        FakePayload.WriteManifest(_root, "win-x64", new JsonObject { ["version"] = version, ["commit"] = commit });
    }

    [Test]
    public void Payload_with_stt_at_the_floor_passes()
    {
        WriteStt("1.3.0", PinnedCommit);

        PayloadVerifier.Verify(_root, "win-x64").Stt!.Commit.ShouldBe(PinnedCommit);
    }

    [Test]
    public void Stt_without_its_executable_exits_1()
    {
        WriteStt("1.3.0", PinnedCommit, withExe: false);

        ShouldFail().Message.ShouldContain("stt/Klacks.Stt.exe");
    }

    [Test]
    public void Stt_below_the_floor_exits_1()
    {
        WriteStt("1.2.0", PinnedCommit);

        ShouldFail().Message.ShouldContain("below the floor");
    }

    [Test]
    public void Stt_with_a_short_commit_exits_1()
    {
        WriteStt("1.3.0", "ac5a352");

        ShouldFail().Message.ShouldContain("no full commit hash");
    }
}

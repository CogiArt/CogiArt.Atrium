// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Cli;
using Atrium.Tool.Tests.Ensure;
using Atrium.Tool.Payload;
using Atrium.Tool.Paths;
using Atrium.Tool.Tests.Support;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;

namespace Atrium.Tool.Tests.Payload;

[TestFixture]
public class ProgramFilesInstallerChannelTests
{
    private const string Rid = "win-x64";
    private string _root = string.Empty;
    private WindowsAtriumLayout _layout = null!;

    [SetUp]
    public void SetUp()
    {
        _root = Path.Combine(Path.GetTempPath(), "atrium-channel-" + Guid.NewGuid().ToString("N"));
        _layout = new WindowsAtriumLayout(Path.Combine(_root, "data"), Path.Combine(_root, "programs"));
    }

    [TearDown]
    public void TearDown()
    {
        if (Directory.Exists(_root))
        {
            Directory.Delete(_root, true);
        }
    }

    [Test]
    public void Dev_payload_replaces_another_build_of_the_same_version()
    {
        var first = Payload("first", PayloadChannels.Dev, "one");
        var second = Payload("second", PayloadChannels.Dev, "two");
        Installer().Install(first, PayloadVerifier.Verify(first, Rid));

        var target = Installer().Install(second, PayloadVerifier.Verify(second, Rid));

        File.ReadAllText(Path.Combine(target, "pgsql", "share", "postgres.bki")).ShouldBe("two");
    }

    [Test]
    public void Release_payload_refuses_an_intact_copy_with_other_files()
    {
        var first = Payload("first", PayloadChannels.Release, "one");
        var second = Payload("second", PayloadChannels.Release, "two");
        var installed = Installer().Install(first, PayloadVerifier.Verify(first, Rid));

        var refusal = Should.Throw<AtriumToolException>(() => Installer().Install(second, PayloadVerifier.Verify(second, Rid)));

        refusal.Message.ShouldContain("Two different builds");
        File.ReadAllText(Path.Combine(installed, "pgsql", "share", "postgres.bki")).ShouldBe("one");
    }

    [Test]
    public void Release_payload_repairs_a_damaged_copy_of_the_same_version()
    {
        var first = Payload("first", PayloadChannels.Release, "one");
        var installed = Installer().Install(first, PayloadVerifier.Verify(first, Rid));
        File.WriteAllText(Path.Combine(installed, "pgsql", "share", "postgres.bki"), "damaged");

        var target = Installer().Install(first, PayloadVerifier.Verify(first, Rid));

        File.ReadAllText(Path.Combine(target, "pgsql", "share", "postgres.bki")).ShouldBe("one");
    }

    private ProgramFilesInstaller Installer() => new(_layout, Rid, new FakeServiceManager(), new FakeAclWriter(), NullLogger.Instance);

    private string Payload(string name, string channel, string content)
    {
        var folder = Path.Combine(_root, name);
        FakePayload.Create(folder);
        File.WriteAllText(Path.Combine(folder, "pgsql", "share", "postgres.bki"), content);
        FakePayload.WriteManifest(folder, Rid);
        var manifest = Path.Combine(folder, "payload.json");
        File.WriteAllText(manifest, File.ReadAllText(manifest).Replace("\"atriumVersion\"", $"\"channel\": \"{channel}\", \"atriumVersion\"", StringComparison.Ordinal));
        return folder;
    }
}

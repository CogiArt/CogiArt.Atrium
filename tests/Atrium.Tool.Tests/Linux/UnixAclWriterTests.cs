// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Paths;
using Shouldly;

namespace Atrium.Tool.Tests.Linux;

[TestFixture]
[Platform("Linux")]
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public class UnixAclWriterTests
{
    private string _root = null!;

    [SetUp]
    public void SetUp() => _root = Directory.CreateTempSubdirectory().FullName;

    [TearDown]
    public void TearDown() => Directory.Delete(_root, true);

    [Test]
    public void App_key_files_are_0600_in_a_0700_folder()
    {
        var writer = new UnixAclWriter();
        var folder = Path.Combine(_root, "admin", "app-keys");
        writer.SetExclusive(folder, WindowsAtriumLayout.AdminAcl);
        var file = Path.Combine(folder, "pennino.key");
        File.WriteAllText(file, "key");

        writer.SetExclusiveFile(file, WindowsAtriumLayout.AdminAcl);

        File.GetUnixFileMode(folder).ShouldBe(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        File.GetUnixFileMode(file).ShouldBe(UnixFileMode.UserRead | UnixFileMode.UserWrite);
    }

    [Test]
    public void A_spec_with_readers_gives_the_registry_style_modes()
    {
        var file = Path.Combine(_root, "atrium.json");
        File.WriteAllText(file, "{}");

        new UnixAclWriter().SetExclusiveFile(file, WindowsAtriumLayout.RegistryFileAcl);

        File.GetUnixFileMode(file).ShouldBe(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead);
    }
}

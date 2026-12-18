// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;
using Atrium.Tool.Constants;
using Atrium.Tool.Paths;
using Atrium.Tool.Tests.Support;
using Shouldly;

namespace Atrium.Tool.Tests.Paths;

[TestFixture]
[Platform("Win")]
[SupportedOSPlatform("windows")]
public class WindowsAclWriterTests
{
    private string _directory = null!;

    [SetUp]
    public void SetUp() => _directory = Directory.CreateTempSubdirectory().FullName;

    [TearDown]
    public void TearDown() => Directory.Delete(_directory, true);

    [Test]
    public void New_folder_gets_exactly_the_given_protected_entries()
    {
        var path = Path.Combine(_directory, "admin");
        var me = WindowsIdentity.GetCurrent().User!.Value;

        new WindowsAclWriter().SetExclusive(path, new AclSpec([me], [WellKnownSids.NetworkService], [WellKnownSids.Users]));

        var acl = new DirectoryInfo(path).GetAccessControl();
        acl.AreAccessRulesProtected.ShouldBeTrue();
        Entries(acl).ShouldBe(
            [(me, FileSystemRights.FullControl), (WellKnownSids.NetworkService, FileSystemRights.Modify | FileSystemRights.Synchronize),
                (WellKnownSids.Users, FileSystemRights.ReadAndExecute | FileSystemRights.Synchronize)],
            ignoreOrder: true);
    }

    [Test]
    public void Existing_folder_loses_inherited_and_foreign_entries()
    {
        var path = Directory.CreateDirectory(Path.Combine(_directory, "logs")).FullName;
        var me = WindowsIdentity.GetCurrent().User!.Value;

        new WindowsAclWriter().SetExclusive(path, new AclSpec([me], [], []));

        var acl = new DirectoryInfo(path).GetAccessControl();
        acl.AreAccessRulesProtected.ShouldBeTrue();
        Entries(acl).ShouldBe([(me, FileSystemRights.FullControl)]);
    }

    [Test]
    public void Reparse_point_target_is_refused()
    {
        var me = WindowsIdentity.GetCurrent().User!.Value;
        var link = Path.Combine(_directory, "link");
        try
        {
            Directory.CreateSymbolicLink(link, _directory);
        }
        catch (Exception failure) when (failure is UnauthorizedAccessException or IOException)
        {
            Assert.Ignore("This account may not create symbolic links.");
        }

        Should.Throw<Cli.AtriumToolException>(() => new WindowsAclWriter().SetExclusive(Path.Combine(link, "x"), new AclSpec([me], [], [])));
        Directory.Delete(link);
    }

    [Test]
    [Category(ElevatedTestGate.Category)]
    public void Admin_folder_acl_is_system_and_administrators_only()
    {
        ElevatedTestGate.Require();
        var layout = new WindowsAtriumLayout(Path.Combine(ElevatedTestGate.Root, "data"), Path.Combine(ElevatedTestGate.Root, "program"));

        new WindowsAclWriter().SetExclusive(layout.Admin, WindowsAtriumLayout.AdminAcl);

        var acl = new DirectoryInfo(layout.Admin).GetAccessControl();
        acl.AreAccessRulesProtected.ShouldBeTrue();
        acl.GetOwner(typeof(SecurityIdentifier))!.Value.ShouldBe(WellKnownSids.Administrators);
        Entries(acl).Select(entry => entry.Sid).ShouldBe([WellKnownSids.LocalSystem, WellKnownSids.Administrators], ignoreOrder: true);
    }

    [Test]
    [Category(ElevatedTestGate.Category)]
    public void Registry_file_is_readable_by_users()
    {
        ElevatedTestGate.Require();
        var layout = new WindowsAtriumLayout(Path.Combine(ElevatedTestGate.Root, "data"), Path.Combine(ElevatedTestGate.Root, "program"));
        new WindowsAclWriter().SetExclusive(layout.Root, WindowsAtriumLayout.RootAcl);
        File.WriteAllText(layout.RegistryFile, "{}");

        var acl = new FileInfo(layout.RegistryFile).GetAccessControl();

        acl.GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>()
            .ShouldContain(rule => rule.IdentityReference.Value == WellKnownSids.Users
                && rule.AccessControlType == AccessControlType.Allow
                && rule.FileSystemRights.HasFlag(FileSystemRights.Read));
        acl.GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>()
            .ShouldNotContain(rule => rule.IdentityReference.Value == WellKnownSids.Users && rule.FileSystemRights.HasFlag(FileSystemRights.WriteData));
    }

    private static List<(string Sid, FileSystemRights Rights)> Entries(DirectorySecurity acl) =>
        acl.GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>()
            .Select(rule => (rule.IdentityReference.Value, rule.FileSystemRights))
            .ToList();
}

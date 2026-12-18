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

        Writer().SetExclusive(path, new AclSpec([me], [WellKnownSids.NetworkService], [WellKnownSids.Users]));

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
        var info = new DirectoryInfo(path);
        var before = info.GetAccessControl();
        before.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(WellKnownSids.Users), FileSystemRights.Modify, AccessControlType.Allow));
        info.SetAccessControl(before);

        Writer().SetExclusive(path, new AclSpec([me], [], []));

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

        Should.Throw<Cli.AtriumToolException>(() => Writer().SetExclusive(Path.Combine(link, "x"), new AclSpec([me], [], [])));
        Directory.Delete(link);
    }

    [Test]
    public void Existing_folder_of_an_untrusted_owner_is_refused()
    {
        var path = Directory.CreateDirectory(Path.Combine(_directory, "planted")).FullName;
        var me = WindowsIdentity.GetCurrent().User!.Value;

        var failure = Should.Throw<Cli.AtriumToolException>(() =>
            new WindowsAclWriter([WellKnownSids.LocalSystem, WellKnownSids.Administrators]).SetExclusive(path, new AclSpec([me], [], [])));

        failure.Message.ShouldContain(path);
    }

    [Test]
    public void List_entry_applies_to_the_folder_only()
    {
        var path = Path.Combine(_directory, "root");
        var me = WindowsIdentity.GetCurrent().User!.Value;

        Writer().SetExclusive(path, new AclSpec([me], [], [], ListSids: [WellKnownSids.Users]));
        File.WriteAllText(Path.Combine(path, "child.txt"), "x");

        new FileInfo(Path.Combine(path, "child.txt")).GetAccessControl().GetAccessRules(true, true, typeof(SecurityIdentifier))
            .Cast<FileSystemAccessRule>().ShouldNotContain(rule => rule.IdentityReference.Value == WellKnownSids.Users);
    }

    [Test]
    public void File_gets_exactly_the_given_protected_entries()
    {
        var path = Path.Combine(_directory, "atrium.json");
        File.WriteAllText(path, "{}");
        var me = WindowsIdentity.GetCurrent().User!.Value;

        Writer().SetExclusiveFile(path, new AclSpec([me], [], [WellKnownSids.Users]));

        var acl = new FileInfo(path).GetAccessControl();
        acl.AreAccessRulesProtected.ShouldBeTrue();
        acl.GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>()
            .Select(rule => rule.IdentityReference.Value).ShouldBe([me, WellKnownSids.Users], ignoreOrder: true);
    }

    [Test]
    [Category(ElevatedTestGate.Category)]
    public void Admin_folder_acl_is_system_and_administrators_only()
    {
        ElevatedTestGate.Require();
        var layout = new WindowsAtriumLayout(ElevatedTestGate.Root, ElevatedTestGate.Root + "-program");

        new WindowsAclWriter().SetExclusive(layout.Root, WindowsAtriumLayout.RootAcl);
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
        var layout = new WindowsAtriumLayout(ElevatedTestGate.Root, ElevatedTestGate.Root + "-program");
        new WindowsAclWriter().SetExclusive(layout.Root, WindowsAtriumLayout.RootAcl);
        File.WriteAllText(layout.RegistryFile, "{}");
        new WindowsAclWriter().SetExclusiveFile(layout.RegistryFile, WindowsAtriumLayout.RegistryFileAcl);

        var acl = new FileInfo(layout.RegistryFile).GetAccessControl();

        acl.GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>()
            .ShouldContain(rule => rule.IdentityReference.Value == WellKnownSids.Users
                && rule.AccessControlType == AccessControlType.Allow
                && rule.FileSystemRights.HasFlag(FileSystemRights.Read));
        acl.GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>()
            .ShouldNotContain(rule => rule.IdentityReference.Value == WellKnownSids.Users && rule.FileSystemRights.HasFlag(FileSystemRights.WriteData));
    }

    private static WindowsAclWriter Writer() =>
        new([WellKnownSids.LocalSystem, WellKnownSids.Administrators, WindowsIdentity.GetCurrent().User!.Value]);

    private static List<(string Sid, FileSystemRights Rights)> Entries(DirectorySecurity acl) =>
        acl.GetAccessRules(true, true, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>()
            .Select(rule => (rule.IdentityReference.Value, rule.FileSystemRights))
            .ToList();
}

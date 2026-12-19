// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Apps;
using Atrium.Tool.Constants;
using Atrium.Tool.Paths;
using Atrium.Tool.Tests.Support;
using Shouldly;

namespace Atrium.Tool.Tests.Apps;

[TestFixture]
public class AppBackupFoldersTests
{
    private const string ServiceSid = "S-1-5-80-1234";

    private string _root = null!;
    private WindowsAtriumLayout _layout = null!;
    private FakeAclWriter _acl = null!;

    [SetUp]
    public void SetUp()
    {
        _root = Directory.CreateTempSubdirectory().FullName;
        _layout = new WindowsAtriumLayout(Path.Combine(_root, "data"), Path.Combine(_root, "program"));
        _acl = new FakeAclWriter();
    }

    [TearDown]
    public void TearDown() => Directory.Delete(_root, true);

    [Test]
    public void App_folder_is_read_only_and_app_made_folder_is_writable_for_the_service_account()
    {
        AppBackupFolders.Ensure(_layout, AppId.Parse("pennino"), ServiceSid, _acl);

        var appFolder = _acl.Calls.Single(call => call.Path == Path.Combine(_layout.BackupsRoot, "pennino")).Spec;
        appFolder.FullControlSids.ShouldBe([WellKnownSids.LocalSystem, WellKnownSids.Administrators]);
        appFolder.ModifySids.ShouldBeEmpty();
        appFolder.ReadSids.ShouldBe([ServiceSid]);
        var appMade = _acl.Calls.Single(call => call.Path == Path.Combine(_layout.BackupsRoot, "pennino", "app-made")).Spec;
        appMade.ModifySids.ShouldBe([ServiceSid]);
        appMade.FullControlSids.ShouldBe([WellKnownSids.LocalSystem, WellKnownSids.Administrators]);
    }

    [Test]
    public void Service_account_must_be_a_sid()
    {
        Should.Throw<ArgumentException>(() => AppBackupFolders.Ensure(_layout, AppId.Parse("pennino"), "Users;Everyone", _acl));
    }
}

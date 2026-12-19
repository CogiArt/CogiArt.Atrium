// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Apps;
using Atrium.Tool.Cli;
using Atrium.Tool.Paths;
using Atrium.Tool.Tests.Support;
using Shouldly;

namespace Atrium.Tool.Tests.Apps;

[TestFixture]
public class AppKeyStoreTests
{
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
    public void Same_key_returned_on_second_call()
    {
        var first = Store().GetOrCreate(AppId.Parse("pennino"));
        var second = Store().GetOrCreate(AppId.Parse("pennino"));

        first.Length.ShouldBe(32);
        second.ShouldBe(first);
    }

    [Test]
    public void Each_app_gets_its_own_key_file_in_the_admin_folder()
    {
        var pennino = Store().GetOrCreate(AppId.Parse("pennino"));
        var regista = Store().GetOrCreate(AppId.Parse("regista"));

        regista.ShouldNotBe(pennino);
        Directory.GetFiles(Path.Combine(_layout.Admin, "app-keys")).Select(Path.GetFileName).Order()
            .ShouldBe(["pennino.key", "regista.key"]);
        _acl.Calls.ShouldContain(call => call.Path == Path.Combine(_layout.Admin, "app-keys") && call.Spec == WindowsAtriumLayout.AdminAcl);
    }

    [Test]
    public void Key_file_holds_only_the_protected_form()
    {
        var key = Store().GetOrCreate(AppId.Parse("pennino"));

        var raw = File.ReadAllBytes(Path.Combine(_layout.Admin, "app-keys", "pennino.key"));
        raw.ShouldNotBe(key);
        raw.ShouldBe(XorProtector.Apply(key));
    }

    [Test]
    public void Damaged_key_file_is_refused_and_never_replaced()
    {
        Store().GetOrCreate(AppId.Parse("pennino"));
        var path = Path.Combine(_layout.Admin, "app-keys", "pennino.key");
        File.WriteAllBytes(path, [1, 2, 3]);

        Should.Throw<AtriumToolException>(() => Store().GetOrCreate(AppId.Parse("pennino")));

        File.ReadAllBytes(path).ShouldBe(new byte[] { 1, 2, 3 });
    }

    [Test]
    [Platform("Win")]
    [System.Runtime.Versioning.SupportedOSPlatform("windows")]
    public void Dpapi_machine_protector_round_trips_and_hides_the_key()
    {
        var protector = new DpapiMachineProtector();
        var key = Enumerable.Range(0, 32).Select(value => (byte)value).ToArray();

        var protectedBytes = protector.Protect(key);

        protectedBytes.ShouldNotBe(key);
        protector.Unprotect(protectedBytes).ShouldBe(key);
    }

    [Test]
    public void Key_written_by_a_concurrent_process_wins_and_is_returned()
    {
        var path = Path.Combine(_layout.Admin, "app-keys", "pennino.key");
        var other = Enumerable.Repeat((byte)7, 32).ToArray();
        var protector = new XorProtector();
        protector.OnProtect = () =>
        {
            protector.OnProtect = null;
            File.WriteAllBytes(path, XorProtector.Apply(other));
        };

        var key = new AppKeyStore(_layout, protector, _acl).GetOrCreate(AppId.Parse("pennino"));

        key.ShouldBe(other);
        Directory.GetFiles(Path.Combine(_layout.Admin, "app-keys")).Select(Path.GetFileName).ShouldBe(["pennino.key"]);
    }

    private AppKeyStore Store() => new(_layout, new XorProtector(), _acl);
}

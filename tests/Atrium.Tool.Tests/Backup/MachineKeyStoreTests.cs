// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Backup;
using Atrium.Tool.Constants;
using Atrium.Tool.Paths;
using Atrium.Tool.Tests.Apps;
using Atrium.Tool.Tests.Support;
using Shouldly;

namespace Atrium.Tool.Tests.Backup;

[TestFixture]
[Platform("Win")]
public class MachineKeyStoreTests
{
    private string _root = null!;
    private WindowsAtriumLayout _layout = null!;

    [SetUp]
    public void SetUp()
    {
        _root = Directory.CreateTempSubdirectory().FullName;
        _layout = new WindowsAtriumLayout(Path.Combine(_root, "data"), Path.Combine(_root, "program"));
        Directory.CreateDirectory(_layout.Admin);
    }

    [TearDown]
    public void TearDown() => Directory.Delete(_root, true);

    [Test]
    public void First_key_is_created_once_and_found_again()
    {
        var store = new MachineKeyStore(_layout, new XorProtector(), new FakeAclWriter());

        var first = store.Current();
        var second = store.Current();

        first.Id.ShouldBe("machine-1");
        second.Key.ShouldBe(first.Key);
        store.Find("machine-1").ShouldBe(first.Key);
        store.Find("machine-../x").ShouldBeNull();
    }

    [Test]
    public void Newest_key_is_chosen_by_number_not_by_text()
    {
        var store = new MachineKeyStore(_layout, new XorProtector(), new FakeAclWriter());
        var folder = Path.Combine(_layout.Admin, AtriumPaths.MachineKeysFolder);
        Directory.CreateDirectory(folder);
        foreach (var number in new[] { 9, 10 })
        {
            File.WriteAllBytes(Path.Combine(folder, $"machine-{number}{AtriumPaths.AppKeyExtension}"), XorProtector.Apply(new byte[32].Select(_ => (byte)number).ToArray()));
        }

        store.Current().Id.ShouldBe("machine-10");
    }

    [Test]
    public void Damaged_key_file_is_refused_and_left_as_it_is()
    {
        var store = new MachineKeyStore(_layout, new XorProtector(), new FakeAclWriter());
        store.Current();
        var path = Path.Combine(_layout.Admin, AtriumPaths.MachineKeysFolder, "machine-1" + AtriumPaths.AppKeyExtension);
        File.WriteAllBytes(path, [1, 2, 3]);

        Should.Throw<Exception>(() => store.Current());
        File.ReadAllBytes(path).ShouldBe([1, 2, 3]);
    }
}

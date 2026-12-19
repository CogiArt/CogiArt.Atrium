// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Backup;
using Atrium.Tool.Cli;
using Atrium.Tool.KeyHelper;
using Atrium.Tool.Paths;
using Atrium.Tool.Registry;
using Atrium.Tool.Tests.Apps;
using Atrium.Tool.Tests.Schema;
using Atrium.Tool.Tests.Support;
using Shouldly;

namespace Atrium.Tool.Tests.KeyHelper;

[TestFixture]
[Platform("Win")]
[System.Runtime.Versioning.SupportedOSPlatform("windows")]
public class KeyHelperFlowTests
{
    private string _root = null!;
    private WindowsAtriumLayout _layout = null!;
    private TestLog _log = null!;
    private RegistryStore _store = null!;
    private bool _elevated;

    [SetUp]
    public void SetUp()
    {
        _root = Directory.CreateTempSubdirectory().FullName;
        _layout = new WindowsAtriumLayout(Path.Combine(_root, "data"), Path.Combine(_root, "program"));
        Directory.CreateDirectory(_layout.Admin);
        _log = new TestLog();
        _store = new RegistryStore(_layout.Root, _log.For<RegistryStore>());
        _elevated = true;
        _store.Write(RegistryJson.Parse(File.ReadAllText(SchemaFiles.SamplePath(SchemaFiles.RegistryEmpty))));
    }

    [TearDown]
    public void TearDown()
    {
        _log.Dispose();
        Directory.Delete(_root, true);
    }

    [Test]
    public void Not_elevated_shows_and_creates_nothing()
    {
        _elevated = false;
        var flow = Flow();

        flow.Inspect().State.ShouldBe(KeyHelperState.NotElevated);
        Should.Throw<AtriumToolException>(() => flow.Begin());
        _store.Read()!.Backup.RecoveryKey.State.ShouldBe(RecoveryKeyState.Missing);
    }

    private static readonly string[][] LaunchArguments =
    [
        [],
        [@"atrium-keyhelper:?key=x&path=C:\x&cmd=rotate"],
        ["--rotate", "--path", @"C:\x", "extra"],
    ];

    [TestCaseSource(nameof(LaunchArguments))]
    public void Url_parameters_are_ignored(string[] arguments)
    {
        KeyHelperLaunch.Start(arguments, Flow()).ShouldBe(new KeyHelperView(KeyHelperState.ReadyToCreate));
    }

    [Test]
    public void Create_needs_the_typed_last_group_and_stores_only_the_public_half()
    {
        var flow = Flow();
        using var pending = flow.Begin();

        Should.Throw<AtriumToolException>(() => flow.Complete(pending, "WRONG"));
        _store.Read()!.Backup.RecoveryKey.State.ShouldBe(RecoveryKeyState.Missing);

        flow.Complete(pending, pending.LastGroup);

        var key = _store.Read()!.Backup.RecoveryKey;
        key.State.ShouldBe(RecoveryKeyState.Confirmed);
        File.ReadAllText(_layout.RegistryFile).ShouldNotContain(pending.Text);
        _log.Sink.AllText.ShouldNotContain(pending.Text);
        _log.Sink.AllText.ShouldContain(key.Id!);
    }

    [Test]
    public void Confirmed_state_creates_nothing_and_names_the_fingerprint()
    {
        var flow = Flow();
        using (var pending = flow.Begin())
        {
            flow.Complete(pending, pending.LastGroup);
        }

        var view = flow.Inspect();

        view.State.ShouldBe(KeyHelperState.AlreadyConfirmed);
        view.Fingerprint.ShouldBe(_store.Read()!.Backup.RecoveryKey.Id);
        var before = File.ReadAllText(_layout.RegistryFile);
        Should.Throw<AtriumToolException>(() => flow.Begin());
        File.ReadAllText(_layout.RegistryFile).ShouldBe(before);
    }

    [Test]
    public void A_key_confirmed_after_the_inspection_is_not_replaced()
    {
        var flow = Flow();
        flow.Inspect().State.ShouldBe(KeyHelperState.ReadyToCreate);
        var other = Flow();
        using (var first = other.Begin())
        {
            other.Complete(first, first.LastGroup);
        }

        var before = File.ReadAllText(_layout.RegistryFile);
        Should.Throw<AtriumToolException>(() => flow.Begin());
        File.ReadAllText(_layout.RegistryFile).ShouldBe(before);
    }

    [Test]
    public void Second_instance_finds_the_mutex_taken()
    {
        var name = @"Local\Atrium.KeyHelper.Test." + Guid.NewGuid().ToString("N");
        using var first = SingleInstance.TryAcquire(name);
        first.ShouldNotBeNull();

        var second = Task.Run(() => SingleInstance.TryAcquire(name)).GetAwaiter().GetResult();

        second.ShouldBeNull();
    }

    private KeyHelperFlow Flow() => new(
        () => _elevated,
        _store,
        new RecoveryKeyService(
            _layout,
            new RecordingLock(Path.Combine(_root, "p.lock")),
            new RecordingLock(Path.Combine(_root, "b.lock")),
            _store,
            new MachineKeyStore(_layout, new XorProtector(), new FakeAclWriter()),
            _log.Redactor,
            _log.For<RecoveryKeyService>()));
}

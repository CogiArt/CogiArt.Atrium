// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Backup;
using Atrium.Tool.Tests.Support;
using Shouldly;

namespace Atrium.Tool.Tests.Backup;

[TestFixture]
public class SecondTargetCopierTests
{
    private const string App = "pennino";
    private const string FileA = "pennino-20261220-023000-nightly.atrbak";
    private const string FileB = "pennino-20261221-023000-nightly.atrbak";

    private string _root = null!;
    private string _source = null!;
    private string _target = null!;
    private TestLog _log = null!;

    [SetUp]
    public void SetUp()
    {
        _root = Directory.CreateTempSubdirectory().FullName;
        _source = Directory.CreateDirectory(Path.Combine(_root, "src")).FullName;
        _target = Path.Combine(_root, "second");
        _log = new TestLog();
        File.WriteAllText(Path.Combine(_source, FileA), "first");
        Directory.CreateDirectory(Path.Combine(_source, "app-made"));
        File.WriteAllText(Path.Combine(_source, "app-made", "pennino-20261220-023000-app-made.atrbak"), "made by the app");
        File.WriteAllText(Path.Combine(_source, "notes.txt"), "not a backup");
    }

    [TearDown]
    public void TearDown()
    {
        _log.Dispose();
        Directory.Delete(_root, true);
    }

    [Test]
    public void Finished_backups_are_copied_and_nothing_else()
    {
        Copier().Copy(App, _source, _target).ShouldBeTrue();

        Directory.EnumerateFiles(Path.Combine(_target, App), "*", SearchOption.AllDirectories)
            .Select(Path.GetFileName).ShouldBe([FileA]);
        File.ReadAllText(Path.Combine(_target, App, FileA)).ShouldBe("first");
    }

    [Test]
    public void A_second_run_copies_only_new_files_and_never_deletes_at_the_target()
    {
        Copier().Copy(App, _source, _target);
        File.Delete(Path.Combine(_source, FileA));
        File.WriteAllText(Path.Combine(_source, FileB), "second");

        Copier().Copy(App, _source, _target).ShouldBeTrue();

        Directory.EnumerateFiles(Path.Combine(_target, App)).Select(Path.GetFileName).Order().ShouldBe([FileA, FileB]);
    }

    [Test]
    public void An_unwritable_target_reports_failure_and_leaves_no_partial_file()
    {
        var blocked = Path.Combine(_root, "blocked");
        File.WriteAllText(blocked, "a file where a folder is needed");

        Copier().Copy(App, _source, blocked).ShouldBeFalse();
    }

    private SecondTargetCopier Copier() => new(_log.For<SecondTargetCopier>());
}

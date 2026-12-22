// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Cli;
using Atrium.Tool.Platform.Linux;
using Atrium.Tool.Processes;
using Atrium.Tool.Tests.Support;
using Shouldly;

namespace Atrium.Tool.Tests.Linux;

[TestFixture]
public class SystemdManagerTests
{
    private string _folder = null!;
    private FakeProcessRunner _runner = null!;

    [SetUp]
    public void SetUp()
    {
        _folder = Directory.CreateTempSubdirectory().FullName;
        _runner = new FakeProcessRunner();
    }

    [TearDown]
    public void TearDown() => Directory.Delete(_folder, true);

    [Test]
    public void Write_creates_the_file_without_a_leftover_and_reloads_systemd()
    {
        Manager().WriteUnit("atrium-speech.service", "[Unit]\n");

        File.ReadAllText(Path.Combine(_folder, "atrium-speech.service")).ShouldBe("[Unit]\n");
        Directory.EnumerateFiles(_folder, "*.partial").ShouldBeEmpty();
        _runner.Calls.Select(call => string.Join(' ', call.Arguments)).ShouldBe(["daemon-reload"]);
        Manager().UnitExists("atrium-speech.service").ShouldBeTrue();
    }

    [Test]
    [Platform("Linux")]
    public void Unit_file_gets_its_final_mode_even_over_a_leftover_partial()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        var partial = Path.Combine(_folder, "atrium-speech.service.partial");
        File.WriteAllText(partial, "old");
        File.SetUnixFileMode(partial, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.OtherWrite);

        Manager().WriteUnit("atrium-speech.service", "[Unit]\n");

        File.GetUnixFileMode(Path.Combine(_folder, "atrium-speech.service"))
            .ShouldBe(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead);
    }

    [Test]
    public void Remove_disables_deletes_and_reloads()
    {
        Manager().WriteUnit("atrium-backup.timer", "x\n");
        _runner.Calls.Clear();

        Manager().RemoveUnit("atrium-backup.timer");

        File.Exists(Path.Combine(_folder, "atrium-backup.timer")).ShouldBeFalse();
        _runner.Calls.Select(call => string.Join(' ', call.Arguments)).ShouldBe(["disable --now atrium-backup.timer", "daemon-reload"]);
    }

    [TestCase("postgresql.service")]
    [TestCase("atrium-x")]
    [TestCase("../etc/atrium-x.service")]
    [TestCase("atrium-x.service ssh.service")]
    [TestCase("atrium-..service")]
    public void Only_atrium_units_can_be_touched(string unit)
    {
        var manager = Manager();

        Should.Throw<AtriumToolException>(() => manager.WriteUnit(unit, "x"));
        Should.Throw<AtriumToolException>(() => manager.Start(unit));
        Should.Throw<AtriumToolException>(() => manager.RemoveUnit(unit));
        _runner.Calls.ShouldBeEmpty();
    }

    [Test]
    public void IsActive_follows_the_exit_code()
    {
        _runner.Behaviour = (_, _) => new ProcessResult(3, string.Empty, string.Empty);

        Manager().IsActive("atrium-postgres.service").ShouldBeFalse();

        _runner.Behaviour = (_, _) => new ProcessResult(0, string.Empty, string.Empty);
        Manager().IsActive("atrium-postgres.service").ShouldBeTrue();
    }

    [Test]
    public void A_failed_start_is_an_error()
    {
        _runner.Behaviour = (_, _) => new ProcessResult(1, string.Empty, "boom");

        Should.Throw<AtriumToolException>(() => Manager().Start("atrium-postgres.service"));
    }

    private SystemdManager Manager() => new(_runner, _folder);
}

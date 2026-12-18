// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Apps;
using Atrium.Tool.Paths;
using Shouldly;

namespace Atrium.Tool.Tests.Paths;

[TestFixture]
public class WindowsAtriumLayoutTests
{
    private static readonly string Data = Path.Combine(Path.GetTempPath(), "atrium-layout-data");
    private static readonly string Program = Path.Combine(Path.GetTempPath(), "atrium-layout-program");

    [Test]
    public void Paths_follow_the_spec_layout()
    {
        var layout = new WindowsAtriumLayout(Data, Program);

        layout.Root.ShouldBe(Data);
        layout.Admin.ShouldBe(Path.Combine(Data, "admin"));
        layout.PgData(19).ShouldBe(Path.Combine(Data, "pgdata", "19"));
        layout.Backups(AppId.Parse("pennino")).ShouldBe(Path.Combine(Data, "backups", "pennino"));
        layout.Logs.ShouldBe(Path.Combine(Data, "logs"));
        layout.SttModels.ShouldBe(Path.Combine(Data, "stt-models"));
        layout.RegistryFile.ShouldBe(Path.Combine(Data, "atrium.json"));
        layout.LockFile.ShouldBe(Path.Combine(Data, "atrium.lock"));
        layout.ProgramRoot("1.0.0").ShouldBe(Path.Combine(Program, "versions", "1.0.0"));
    }

    [Test]
    [Platform("Win")]
    public void Production_roots_are_program_data_and_program_files()
    {
        var layout = WindowsAtriumLayout.Production();

        layout.Root.ShouldBe(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Atrium"));
        layout.ProgramRoot("1.0.0").ShouldStartWith(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Atrium"));
    }

    [TestCase("..\\x")]
    [TestCase("a/b")]
    [TestCase("")]
    public void Version_that_is_not_a_plain_version_is_refused(string version)
    {
        Should.Throw<ArgumentException>(() => new WindowsAtriumLayout(Data, Program).ProgramRoot(version));
    }

    [Test]
    public void Relative_roots_are_refused()
    {
        Should.Throw<ArgumentException>(() => new WindowsAtriumLayout("data", Program));
    }
}

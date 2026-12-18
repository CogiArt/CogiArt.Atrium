// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Diagnostics;
using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Paths;
using Shouldly;

namespace Atrium.Tool.Tests.Paths;

[TestFixture]
public class PathGuardTests
{
    private string _directory = null!;

    [SetUp]
    public void SetUp() => _directory = Directory.CreateTempSubdirectory().FullName;

    [TearDown]
    public void TearDown()
    {
        foreach (var entry in new DirectoryInfo(_directory).EnumerateFileSystemInfos())
        {
            if (entry.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                entry.Delete();
            }
        }

        Directory.Delete(_directory, true);
    }

    [Test]
    public void Plain_path_passes()
    {
        var existing = Directory.CreateDirectory(Path.Combine(_directory, "a", "b")).FullName;

        Should.NotThrow(() => PathGuard.EnsureNoReparsePoint(Path.Combine(existing, "not-yet", "file.json")));
    }

    [Test]
    [Platform("Win")]
    public void Junction_in_ancestor_is_refused()
    {
        var target = Directory.CreateDirectory(Path.Combine(_directory, "target")).FullName;
        var junction = Path.Combine(_directory, "junction");
        RunCmd($"mklink /J \"{junction}\" \"{target}\"");
        Directory.CreateDirectory(Path.Combine(target, "inner"));

        var failure = Should.Throw<AtriumToolException>(() => PathGuard.EnsureNoReparsePoint(Path.Combine(junction, "inner", "file.json")));

        failure.Code.ShouldBe(AtriumExitCode.Error);
        failure.Message.ShouldContain(junction);
    }

    [Test]
    public void Symlinked_directory_in_ancestor_is_refused()
    {
        var target = Directory.CreateDirectory(Path.Combine(_directory, "target")).FullName;
        var link = Path.Combine(_directory, "link");
        CreateOrIgnore(() => Directory.CreateSymbolicLink(link, target));

        Should.Throw<AtriumToolException>(() => PathGuard.EnsureNoReparsePoint(Path.Combine(link, "file.json")))
            .Code.ShouldBe(AtriumExitCode.Error);
    }

    [Test]
    public void Symlink_file_is_refused()
    {
        var target = Path.Combine(_directory, "target.json");
        File.WriteAllText(target, "{}");
        var link = Path.Combine(_directory, "atrium.json");
        CreateOrIgnore(() => File.CreateSymbolicLink(link, target));

        Should.Throw<AtriumToolException>(() => PathGuard.EnsureNoReparsePoint(link)).Code.ShouldBe(AtriumExitCode.Error);
    }

    [Test]
    public void Dangling_symlink_file_is_refused()
    {
        var link = Path.Combine(_directory, "atrium.json");
        CreateOrIgnore(() => File.CreateSymbolicLink(link, Path.Combine(_directory, "missing.json")));

        Should.Throw<AtriumToolException>(() => PathGuard.EnsureNoReparsePoint(link)).Code.ShouldBe(AtriumExitCode.Error);
    }

    [Test]
    public void Relative_path_is_refused()
    {
        Should.Throw<AtriumToolException>(() => PathGuard.EnsureNoReparsePoint(Path.Combine("relative", "file.json")))
            .Code.ShouldBe(AtriumExitCode.Error);
    }

    [TestCase("\\\\server\\share\\atrium.json")]
    [TestCase("\\\\?\\C:\\ProgramData\\atrium.json")]
    [TestCase("\\\\.\\pipe\\atrium")]
    [Platform("Win")]
    public void Network_and_device_paths_are_refused(string path)
    {
        Should.Throw<AtriumToolException>(() => PathGuard.EnsureNoReparsePoint(path)).Code.ShouldBe(AtriumExitCode.Error);
    }

    private static void CreateOrIgnore(Action create)
    {
        try
        {
            create();
        }
        catch (Exception failure) when (failure is UnauthorizedAccessException or IOException)
        {
            Assert.Ignore("This account may not create symbolic links: " + failure.Message);
        }
    }

    private static void RunCmd(string command)
    {
        using var process = Process.Start(new ProcessStartInfo("cmd.exe", "/c " + command)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        })!;
        process.WaitForExit();
        process.ExitCode.ShouldBe(0, process.StandardError.ReadToEnd());
    }
}

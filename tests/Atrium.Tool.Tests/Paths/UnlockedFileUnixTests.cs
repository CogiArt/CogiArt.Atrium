// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Text;
using Atrium.Tool.Paths;
using Shouldly;

namespace Atrium.Tool.Tests.Paths;

[TestFixture]
[Platform("Linux")]
public class UnlockedFileUnixTests
{
    private const string Content = "first\nsecond\n";

    private string _directory = null!;

    private string FilePath => Path.Combine(_directory, "file.txt");

    [SetUp]
    public void SetUp()
    {
        _directory = Directory.CreateTempSubdirectory().FullName;
        File.WriteAllText(FilePath, Content);
    }

    [TearDown]
    public void TearDown() => Directory.Delete(_directory, true);

    [Test]
    public void Every_read_works_while_another_handle_holds_the_file_locked()
    {
        using var holder = LockedFile.Hold(FilePath);

        UnlockedFile.ReadAllText(FilePath).ShouldBe(Content);
        UnlockedFile.ReadAllBytes(FilePath).ShouldBe(Encoding.UTF8.GetBytes(Content));
        UnlockedFile.ReadLines(FilePath).ShouldBe(["first", "second"]);
        using var stream = UnlockedFile.OpenRead(FilePath);
        stream.Length.ShouldBe(Content.Length);
    }

    [Test]
    public void Copy_of_a_locked_file_keeps_content_and_write_time()
    {
        var written = new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc);
        File.SetLastWriteTimeUtc(FilePath, written);
        var target = Path.Combine(_directory, "copy.txt");
        File.WriteAllText(target, "older and longer than the source");
        using var holder = LockedFile.Hold(FilePath);

        UnlockedFile.Copy(FilePath, target);

        File.ReadAllText(target).ShouldBe(Content);
        File.GetLastWriteTimeUtc(target).ShouldBe(written);
    }

    [Test]
    public void A_missing_file_is_reported_as_not_found()
    {
        Should.Throw<FileNotFoundException>(() => UnlockedFile.ReadAllText(Path.Combine(_directory, "none")));
    }
}

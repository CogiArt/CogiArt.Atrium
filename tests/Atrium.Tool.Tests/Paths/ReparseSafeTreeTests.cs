// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Cli;
using Atrium.Tool.Paths;
using Shouldly;

namespace Atrium.Tool.Tests.Paths;

[TestFixture]
public class ReparseSafeTreeTests
{
    private string _directory = null!;

    [SetUp]
    public void SetUp() => _directory = Directory.CreateTempSubdirectory().FullName;

    [TearDown]
    public void TearDown() => Directory.Delete(_directory, true);

    [Test]
    public void Nested_tree_is_deleted()
    {
        var root = Path.Combine(_directory, "root");
        Directory.CreateDirectory(Path.Combine(root, "a", "b"));
        File.WriteAllText(Path.Combine(root, "a", "b", "file.txt"), "x");
        File.WriteAllText(Path.Combine(root, "top.txt"), "x");

        ReparseSafeTree.Delete(root);

        Directory.Exists(root).ShouldBeFalse();
    }

    [Test]
    public void Read_only_files_and_folders_are_deleted()
    {
        var root = Path.Combine(_directory, "root");
        var inner = Directory.CreateDirectory(Path.Combine(root, "inner"));
        var file = Path.Combine(inner.FullName, "locked.txt");
        File.WriteAllText(file, "x");
        File.SetAttributes(file, FileAttributes.ReadOnly);
        inner.Attributes |= FileAttributes.ReadOnly;

        ReparseSafeTree.Delete(root);

        Directory.Exists(root).ShouldBeFalse();
    }

    [Test]
    public void Symbolic_links_inside_are_removed_without_touching_their_targets()
    {
        var root = Directory.CreateDirectory(Path.Combine(_directory, "root")).FullName;
        var outside = Directory.CreateDirectory(Path.Combine(_directory, "outside")).FullName;
        var keep = Path.Combine(outside, "keep.txt");
        File.WriteAllText(keep, "keep");
        try
        {
            Directory.CreateSymbolicLink(Path.Combine(root, "folder-link"), outside);
            File.CreateSymbolicLink(Path.Combine(root, "file-link"), keep);
        }
        catch (Exception failure) when (failure is UnauthorizedAccessException or IOException)
        {
            Assert.Ignore("This account may not create symbolic links: " + failure.Message);
        }

        ReparseSafeTree.Delete(root);

        Directory.Exists(root).ShouldBeFalse();
        File.ReadAllText(keep).ShouldBe("keep");
    }

    [Test]
    public void Root_that_is_a_symbolic_link_is_refused()
    {
        var outside = Directory.CreateDirectory(Path.Combine(_directory, "outside")).FullName;
        var link = Path.Combine(_directory, "link");
        try
        {
            Directory.CreateSymbolicLink(link, outside);
        }
        catch (Exception failure) when (failure is UnauthorizedAccessException or IOException)
        {
            Assert.Ignore("This account may not create symbolic links: " + failure.Message);
        }

        Should.Throw<AtriumToolException>(() => ReparseSafeTree.Delete(link));

        Directory.Exists(outside).ShouldBeTrue();
    }
}

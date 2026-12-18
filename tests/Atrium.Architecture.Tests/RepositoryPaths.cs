// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

namespace Atrium.Architecture.Tests;

/// <summary>
/// Finds the repository root above the test directory and lists the C# sources the guards scan, without build output.
/// </summary>
internal static class RepositoryPaths
{
    private const string SolutionFile = "Atrium.slnx";
    private const string SourceFolder = "src";
    private const string TestFolder = "tests";
    private const string SourcePattern = "*.cs";
    private static readonly string[] ExcludedSegments = ["bin", "obj"];

    private static readonly Lazy<string> Root = new(FindRepositoryRoot);

    internal static string RepositoryRoot() => Root.Value;

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, SolutionFile)))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("Repository root not found above the test directory.");
    }

    internal static IEnumerable<string> ProductSourceFiles() => SourceFiles(Path.Combine(RepositoryRoot(), SourceFolder));

    internal static IEnumerable<string> AllSourceFiles() =>
        ProductSourceFiles().Concat(SourceFiles(Path.Combine(RepositoryRoot(), TestFolder)));

    internal static string Relative(string path) =>
        Path.GetRelativePath(RepositoryRoot(), path).Replace(Path.DirectorySeparatorChar, '/');

    private static IEnumerable<string> SourceFiles(string root) =>
        Directory.EnumerateFiles(root, SourcePattern, SearchOption.AllDirectories)
            .Where(path => !Path.GetRelativePath(root, path)
                .Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar)
                .Any(segment => ExcludedSegments.Contains(segment)));
}

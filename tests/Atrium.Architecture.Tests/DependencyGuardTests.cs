// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Xml.Linq;
using Shouldly;

namespace Atrium.Architecture.Tests;

[TestFixture]
public class DependencyGuardTests
{
    private const string FormatProject = "src/Atrium.Backup.Format/Atrium.Backup.Format.csproj";
    private static readonly string[] SharedPropertyFiles = ["Directory.Build.props", "Directory.Build.targets", "Directory.Packages.props"];
    private static readonly string[] ForbiddenInFormatProject = ["PackageReference", "ProjectReference", "GlobalPackageReference"];
    private static readonly string[] ForbiddenInSharedFiles = ["PackageReference", "GlobalPackageReference"];

    [Test]
    public void Backup_format_package_has_no_package_or_project_references()
    {
        var project = XDocument.Load(Path.Combine(RepositoryPaths.RepositoryRoot(), FormatProject));

        project.Descendants().Where(element => ForbiddenInFormatProject.Contains(element.Name.LocalName)).ShouldBeEmpty();
    }

    [Test]
    public void Shared_build_files_add_no_package_to_every_project()
    {
        var offenders = SharedPropertyFiles
            .Select(name => Path.Combine(RepositoryPaths.RepositoryRoot(), name))
            .Where(File.Exists)
            .SelectMany(path => XDocument.Load(path).Descendants()
                .Where(element => ForbiddenInSharedFiles.Contains(element.Name.LocalName))
                .Select(element => $"{Path.GetFileName(path)}: {element}"))
            .ToList();

        offenders.ShouldBeEmpty();
    }
}

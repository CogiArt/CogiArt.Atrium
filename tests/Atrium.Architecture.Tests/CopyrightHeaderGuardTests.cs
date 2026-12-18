// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Text;
using Shouldly;

namespace Atrium.Architecture.Tests;

[TestFixture]
public class CopyrightHeaderGuardTests
{
    private const string Body = "namespace Sample;\n";

    [Test]
    public void Every_source_file_starts_with_the_copyright_header()
    {
        var offenders = RepositoryPaths.AllSourceFiles()
            .Where(path => !CopyrightHeaderRule.HasHeader(File.ReadAllBytes(path)))
            .Select(RepositoryPaths.Relative)
            .ToList();

        offenders.ShouldBeEmpty();
    }

    [Test]
    public void Missing_header_fails()
    {
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".cs");
        File.WriteAllText(path, Body, new UTF8Encoding(false));
        try
        {
            CopyrightHeaderRule.HasHeader(File.ReadAllBytes(path)).ShouldBeFalse();
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Test]
    public void Header_preceded_by_a_byte_order_mark_fails()
    {
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".cs");
        File.WriteAllText(path, CopyrightHeaderRule.Header + "\n\n" + Body, new UTF8Encoding(true));
        try
        {
            CopyrightHeaderRule.HasHeader(File.ReadAllBytes(path)).ShouldBeFalse();
        }
        finally
        {
            File.Delete(path);
        }
    }

    [Test]
    public void Header_followed_by_more_text_on_line_one_fails()
    {
        CopyrightHeaderRule.HasHeader(Encoding.UTF8.GetBytes(CopyrightHeaderRule.Header + "-x\n\n" + Body)).ShouldBeFalse();
    }

    [Test]
    public void Header_on_line_one_passes()
    {
        CopyrightHeaderRule.HasHeader(Encoding.UTF8.GetBytes(CopyrightHeaderRule.Header + "\n\n" + Body)).ShouldBeTrue();
    }
}

// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Shouldly;

namespace Atrium.Tool.Tests;

[TestFixture]
public class ProgramTests
{
    private const int UsageExitCode = 2;

    [Test]
    public void No_arguments_returns_usage_exit_code()
    {
        var exitCode = Program.Main([]);

        exitCode.ShouldBe(UsageExitCode);
    }
}

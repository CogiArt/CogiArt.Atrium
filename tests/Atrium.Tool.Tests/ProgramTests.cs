// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Shouldly;

namespace Atrium.Tool.Tests;

[TestFixture]
public class ProgramTests
{
    private const int UsageExitCode = 2;
    private const string Password = "hunter2-not-for-logs";

    [Test]
    public void No_arguments_returns_usage_exit_code()
    {
        var exitCode = Program.Main([]);

        exitCode.ShouldBe(UsageExitCode);
    }

    [Test]
    public void Unhandled_error_is_logged_redacted_and_exits_1()
    {
        using var error = new StringWriter();

        var exitCode = Program.Run([], error, (_, _) => throw new InvalidOperationException("Host=127.0.0.1;Password=" + Password));

        exitCode.ShouldBe((int)AtriumExitCode.Error);
        error.ToString().ShouldContain("InvalidOperationException");
        error.ToString().ShouldNotContain(Password);
    }

    [Test]
    public void Tool_exception_returns_its_code_and_message()
    {
        using var error = new StringWriter();

        var exitCode = Program.Run([], error, (_, _) => throw new AtriumToolException(AtriumExitCode.PortProblem, "Port 5580 is taken."));

        exitCode.ShouldBe((int)AtriumExitCode.PortProblem);
        error.ToString().ShouldContain("Port 5580 is taken.");
    }

    [Test]
    public void Command_result_is_returned()
    {
        using var error = new StringWriter();

        Program.Run([], error, (_, _) => (int)AtriumExitCode.Ok).ShouldBe((int)AtriumExitCode.Ok);
    }
}

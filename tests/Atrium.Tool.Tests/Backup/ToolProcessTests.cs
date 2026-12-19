// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Backup;
using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Tests.Support;
using Shouldly;

namespace Atrium.Tool.Tests.Backup;

[TestFixture]
[Platform("Win")]
public class ToolProcessTests
{
    private const string Shell = "cmd.exe";
    private TestLog _log = null!;

    [SetUp]
    public void SetUp() => _log = new TestLog();

    [TearDown]
    public void TearDown() => _log.Dispose();

    [Test]
    public async Task Exit_code_zero_returns_the_output_and_passes_the_environment_variable()
    {
        var result = await Tool().RunAsync(Shell, ["/c", "echo %SECRET_VAR%"], new Dictionary<string, string> { ["SECRET_VAR"] = "value1" }, TimeSpan.FromSeconds(30), CancellationToken.None);

        result.Output.Trim().ShouldBe("value1");
    }

    [Test]
    public async Task Non_zero_exit_throws_with_the_error_text_and_a_long_error_stream_does_not_block()
    {
        var script = "for /l %i in (1,1,20000) do @echo line %i 1>&2 & exit /b 3";
        var failure = await Should.ThrowAsync<AtriumToolException>(() => Tool().RunAsync(Shell, ["/c", script], new Dictionary<string, string>(), TimeSpan.FromSeconds(60), CancellationToken.None));

        failure.Message.ShouldContain("exit code 3");
        failure.Code.ShouldBe(AtriumExitCode.Error);
    }

    [Test]
    public async Task Timeout_kills_the_process_and_throws()
    {
        var failure = await Should.ThrowAsync<AtriumToolException>(
            () => Tool().RunAsync(Shell, ["/c", "ping -n 30 127.0.0.1 > nul"], new Dictionary<string, string>(), TimeSpan.FromMilliseconds(500), CancellationToken.None));

        failure.Message.ShouldContain("did not finish");
    }

    [Test]
    public async Task Cancel_kills_the_process_and_throws_cancelled()
    {
        using var cancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(500));

        await Should.ThrowAsync<OperationCanceledException>(
            () => Tool().RunAsync(Shell, ["/c", "ping -n 30 127.0.0.1 > nul"], new Dictionary<string, string>(), TimeSpan.FromMinutes(1), cancel.Token));
    }

    private ToolProcess Tool() => new(_log.For<ToolProcess>());
}

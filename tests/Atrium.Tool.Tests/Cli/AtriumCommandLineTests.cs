// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Ensure;
using Shouldly;

namespace Atrium.Tool.Tests.Cli;

[TestFixture]
public class AtriumCommandLineTests
{
    private EnsureOptions? _received;
    private StringWriter _error = null!;

    [SetUp]
    public void SetUp()
    {
        _received = null;
        _error = new StringWriter();
    }

    [TearDown]
    public void TearDown() => _error.Dispose();

    [Test]
    public void Ensure_passes_all_options()
    {
        var code = Invoke("ensure", "--payload", "C:\\p", "--language", "1031", "--app-hint", "distill", "--allow-legacy-distill", "--relabel");

        code.ShouldBe(0);
        _received.ShouldBe(new EnsureOptions("C:\\p", "1031", "distill", AllowLegacyDistill: true, Relabel: true));
    }

    [Test]
    public void Ensure_without_payload_uses_the_folder_above_the_tool()
    {
        Invoke("ensure").ShouldBe(0);

        _received!.PayloadDir.ShouldBe(Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..")));
        _received.Language.ShouldBeNull();
        _received.AllowLegacyDistill.ShouldBeFalse();
    }

    [TestCase]
    [TestCase("bogus")]
    [TestCase("ensure", "--unknown")]
    public void Unknown_or_missing_command_is_usage_exit_2(params string[] args)
    {
        Invoke(args).ShouldBe((int)AtriumExitCode.Usage);
        _received.ShouldBeNull();
    }

    [Test]
    public void Tool_failures_reach_the_caller_unchanged()
    {
        var failure = Should.Throw<AtriumToolException>(() => AtriumCommandLine.Invoke(
            ["ensure"], _ => throw new AtriumToolException(AtriumExitCode.PortProblem, "taken"), _error));

        failure.Code.ShouldBe(AtriumExitCode.PortProblem);
    }

    private int Invoke(params string[] args) => AtriumCommandLine.Invoke(args, options =>
    {
        _received = options;
        return 0;
    }, _error);
}

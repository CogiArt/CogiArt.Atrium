// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Ensure;
using Atrium.Tool.Status;
using Shouldly;

namespace Atrium.Tool.Tests.Cli;

[TestFixture]
public class AtriumCommandLineTests
{
    private EnsureOptions? _received;
    private StatusOptions? _status;
    private StringWriter _error = null!;

    [SetUp]
    public void SetUp()
    {
        _received = null;
        _status = null;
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
            ["ensure"], new AtriumCommands(_ => throw new AtriumToolException(AtriumExitCode.PortProblem, "taken"), _ => 0), _error));

        failure.Code.ShouldBe(AtriumExitCode.PortProblem);
    }

    [TestCase(new[] { "status" }, false, false)]
    [TestCase(new[] { "status", "--public" }, true, false)]
    [TestCase(new[] { "status", "--public", "--json" }, true, true)]
    public void Status_passes_public_and_json(string[] args, bool publicOnly, bool json)
    {
        Invoke(args).ShouldBe(0);

        _status.ShouldBe(new StatusOptions(publicOnly, json));
        _received.ShouldBeNull();
    }

#if DEBUG
    [Test]
    public void Debug_lock_probe_is_hidden_and_passes_its_options()
    {
        (int Hold, string Record)? received = null;
        var commands = new AtriumCommands(_ => 0, _ => 0, (hold, record) =>
        {
            received = (hold, record);
            return 0;
        });

        AtriumCommandLine.Invoke(["dev-lock-probe", "--hold-ms", "1500", "--record", "r.txt"], commands, _error).ShouldBe(0);

        received.ShouldBe((1500, "r.txt"));
    }
#else
    [Test]
    public void Release_build_has_no_lock_probe()
    {
        var commands = new AtriumCommands(_ => 0, _ => 0, (_, _) => 0);

        AtriumCommandLine.Invoke(["dev-lock-probe", "--hold-ms", "1", "--record", "r.txt"], commands, _error).ShouldBe((int)AtriumExitCode.Usage);
    }
#endif

    private int Invoke(params string[] args) => AtriumCommandLine.Invoke(
        args,
        new AtriumCommands(
            options =>
            {
                _received = options;
                return 0;
            },
            options =>
            {
                _status = options;
                return 0;
            }),
        _error);
}

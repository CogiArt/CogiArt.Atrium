// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Platform.Docker;
using Shouldly;

namespace Atrium.Tool.Tests.Docker;

[TestFixture]
public class DockerCommandsTests
{
    private List<string> _ran = null!;

    [SetUp]
    public void SetUp() => _ran = [];

    [TestCase("unregister-app --app appa")]
    [TestCase("status")]
    [TestCase("remove")]
    [TestCase("backup --all")]
    [TestCase("restore --app appa --backup file.atrbak")]
    [TestCase("models add --app appa --model parakeet-tdt-0.6b-v3-int8")]
    [TestCase("rotate-recovery-key")]
    [TestCase("backup-target --clear")]
    public void Commands_without_a_docker_implementation_are_usage_errors(string line)
    {
        var failure = Should.Throw<AtriumToolException>(() => Invoke(line));

        failure.Code.ShouldBe(AtriumExitCode.Usage);
        failure.Message.ShouldContain("not supported in the Docker flavour yet");
        _ran.ShouldBeEmpty();
    }

    [TestCase("ensure", "ensure")]
    [TestCase("register-app --app appa --service-account 10001 --service-name appa --secrets-out /s", "register-app")]
    public void Ensure_and_register_app_still_run(string line, string expected)
    {
        Invoke(line).ShouldBe(0);

        _ran.ShouldBe([expected]);
    }

    private int Invoke(string line)
    {
        var commands = new AtriumCommands(
            _ => Record("ensure"),
            _ => Record("status"),
            RegisterApp: _ => Record("register-app"),
            UnregisterApp: (_, _) => Record("unregister-app"),
            Remove: _ => Record("remove"),
            Models: _ => Record("models"),
            Backup: _ => Record("backup"),
            Restore: _ => Record("restore"),
            RotateRecoveryKey: () => Record("rotate-recovery-key"),
            BackupTarget: _ => Record("backup-target"));
        return AtriumCommandLine.Invoke(line.Split(' '), DockerCommands.Restrict(commands), TextWriter.Null);
    }

    private int Record(string command)
    {
        _ran.Add(command);
        return 0;
    }
}

// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Net;
using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Paths;
using Atrium.Tool.Platform.Linux;
using Atrium.Tool.Ports;
using Atrium.Tool.Processes;
using Atrium.Tool.Logging;
using Atrium.Tool.Tests.Ensure;
using Atrium.Tool.Tests.Ports;
using Atrium.Tool.Tests.Support;
using Shouldly;

namespace Atrium.Tool.Tests.Linux;

[TestFixture]
[Platform("Linux")]
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public class LinuxSpeechProvisionerTests
{
    private string _root = null!;
    private LinuxAtriumLayout _layout = null!;
    private FakeProcessRunner _runner = null!;
    private FakeSystemd _systemd = null!;
    private FakeSpeechProbe _probe = null!;
    private TestLog _log = null!;

    [SetUp]
    public void SetUp()
    {
        _root = Directory.CreateTempSubdirectory().FullName;
        _layout = new LinuxAtriumLayout(Path.Combine(_root, "etc"), Path.Combine(_root, "var"), Path.Combine(_root, "usr"), Path.Combine(_root, "pgdata"), Path.Combine(_root, "lock", "atrium.lock"));
        Directory.CreateDirectory(_layout.Admin);
        _runner = new FakeProcessRunner();
        _systemd = new FakeSystemd();
        _probe = new FakeSpeechProbe();
        _log = new TestLog();
    }

    [TearDown]
    public void TearDown()
    {
        _log.Dispose();
        Directory.Delete(_root, true);
    }

    [Test]
    public async Task First_run_creates_the_user_files_unit_and_returns_the_service_section()
    {
        _runner.Behaviour = (file, _) => file == "id" ? throw new AtriumToolException(AtriumExitCode.Error, "no such user") : new ProcessResult(0, string.Empty, string.Empty);

        var section = await Provisioner().EnsureAsync("/opt/atrium/stt/Klacks.Stt", "1.3.0", null, CancellationToken.None);

        section.Port.ShouldBe(AtriumDefaults.SpeechFirstPort);
        section.Version.ShouldBe("1.3.0");
        _runner.Calls.ShouldContain(call => call.FileName == "useradd");
        _systemd.Units.ShouldContainKey(LinuxSpeechProvisioner.UnitName);
        _systemd.Units[LinuxSpeechProvisioner.UnitName].ShouldContain("ExecStart=\"/opt/atrium/stt/Klacks.Stt\"");
        _systemd.Enabled.ShouldContain(LinuxSpeechProvisioner.UnitName);
        File.Exists(Path.Combine(_layout.Speech, AtriumPaths.SpeechAdminTokenFile)).ShouldBeTrue();
        File.ReadAllText(Path.Combine(_layout.Speech, AtriumPaths.SpeechClientsFile)).ShouldStartWith("#");
        var environment = File.ReadAllText(Path.Combine(_layout.Admin, SystemdUnits.SpeechEnvironmentFile));
        environment.ShouldContain("ASPNETCORE_URLS=http://127.0.0.1:" + section.Port);
        environment.ShouldContain("Stt__ApiKeyFile=");
        environment.ShouldNotContain(File.ReadAllText(Path.Combine(_layout.Speech, AtriumPaths.SpeechAdminTokenFile)).Trim());
        File.GetUnixFileMode(Path.Combine(_layout.Speech, AtriumPaths.SpeechAdminTokenFile)).ShouldBe(UnixFileMode.UserRead);
        _runner.Calls.ShouldContain(call => call.FileName == "chown" && call.Arguments[0] == "atrium-speech:atrium-speech" && call.Arguments[1].EndsWith("admin-token", StringComparison.Ordinal));
        _runner.Calls.ShouldContain(call => call.FileName == "chown" && call.Arguments[0] == "root:atrium-speech" && call.Arguments[1].EndsWith(".partial", StringComparison.Ordinal));
    }

    [Test]
    public async Task Existing_user_is_kept_and_the_recorded_port_is_reused()
    {
        var section = await Provisioner().EnsureAsync("/x/Klacks.Stt", "1.3.0", new Atrium.Tool.Registry.SttSection("1.3.0", 5577, "http://127.0.0.1:5577/"), CancellationToken.None);

        section.Port.ShouldBe(5577);
        _runner.Calls.ShouldNotContain(call => call.FileName == "useradd");
    }

    [Test]
    public void A_service_that_answers_without_a_key_is_refused()
    {
        _probe.WithoutKey = HttpStatusCode.OK;

        Should.Throw<AtriumToolException>(() => Provisioner().EnsureAsync("/x/Klacks.Stt", "1.3.0", null, CancellationToken.None).GetAwaiter().GetResult())
            .Message.ShouldContain("not 401");
    }

    [Test]
    public void A_different_running_version_is_refused()
    {
        _probe.Version = "9.9.9";

        Should.Throw<AtriumToolException>(() => Provisioner().EnsureAsync("/x/Klacks.Stt", "1.3.0", null, CancellationToken.None).GetAwaiter().GetResult())
            .Message.ShouldContain("different version");
    }

    [Test]
    public void A_service_that_never_gets_healthy_stops_ensure()
    {
        _probe.Health = null;

        Should.Throw<AtriumToolException>(() => new LinuxSpeechProvisioner(_layout, _systemd, _runner, new FakePortProbe(), _probe, new SecretRedactor(), _log.For<LinuxSpeechProvisioner>(), TimeSpan.FromMilliseconds(300))
            .EnsureAsync("/x/Klacks.Stt", "1.3.0", null, CancellationToken.None).GetAwaiter().GetResult()).Code.ShouldBe(AtriumExitCode.Unhealthy);
    }

    private LinuxSpeechProvisioner Provisioner() =>
        new(_layout, _systemd, _runner, new FakePortProbe(), _probe, new SecretRedactor(), _log.For<LinuxSpeechProvisioner>(), TimeSpan.FromSeconds(2));
}

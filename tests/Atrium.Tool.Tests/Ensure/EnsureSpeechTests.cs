// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Text.Json.Nodes;
using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Ensure;
using Atrium.Tool.Localization;
using Atrium.Tool.Locking;
using Atrium.Tool.Paths;
using Atrium.Tool.Postgres;
using Atrium.Tool.Processes;
using Atrium.Tool.Registry;
using Atrium.Tool.Speech;
using Atrium.Tool.Tests.Logging;
using Atrium.Tool.Tests.Payload;
using Atrium.Tool.Tests.Ports;
using Atrium.Tool.Tests.Support;
using Shouldly;

namespace Atrium.Tool.Tests.Ensure;

[TestFixture]
public class EnsureSpeechTests
{
    private const string Commit = "ac5a35205262116bbb9b1b686224e0b7fe433b68";

    private string _root = null!;
    private WindowsAtriumLayout _layout = null!;
    private FakeServiceManager _services = null!;
    private FakeAclWriter _acl = null!;
    private FakeSpeechProbe _speech = null!;
    private FakePortProbe _ports = null!;
    private Dictionary<int, string> _owners = null!;
    private TestLog _log = null!;

    [SetUp]
    public void SetUp()
    {
        _root = Directory.CreateTempSubdirectory().FullName;
        _layout = new WindowsAtriumLayout(Path.Combine(_root, "data"), Path.Combine(_root, "program"));
        _services = new FakeServiceManager();
        _acl = new FakeAclWriter();
        _speech = new FakeSpeechProbe();
        _ports = new FakePortProbe();
        _owners = [];
        _log = new TestLog();
    }

    [TearDown]
    public void TearDown()
    {
        _log.Dispose();
        Directory.Delete(_root, true);
    }

    [Test]
    public async Task Ensure_sets_up_the_speech_service_and_records_it()
    {
        await Run();

        var service = _services.Services[AtriumNames.SpeechService];
        service.Account.ShouldBe(@"NT SERVICE\AtriumSpeech");
        service.BinaryPathWithArgs.ShouldBe("\"" + Path.Combine(_layout.ProgramRoot("1.0.0"), "stt", "Klacks.Stt.exe") + "\"");
        service.Environment.ShouldBe(
        [
            "ASPNETCORE_URLS=http://127.0.0.1:5575",
            "Stt__ApiKeyFile=" + Path.Combine(_layout.Speech, "admin-token"),
            "Stt__ClientKeyFile=" + Path.Combine(_layout.Speech, "clients"),
            "Stt__ModelDirectory=" + _layout.SttModels,
            "Stt__IdleUnloadSeconds=300",
        ]);
        service.DisplayName.ShouldNotBeNullOrWhiteSpace();
        _services.Running.ShouldContain(AtriumNames.SpeechService);
        Store().Read()!.Stt.ShouldBe(new SttSection("1.3.0", 5575, "http://127.0.0.1:5575/"));
        _speech.Calls.ShouldContain("/version anonymous");
    }

    [Test]
    public async Task Speech_service_never_starts_without_key_files()
    {
        var checkedAtStart = false;
        _services.OnStart = name =>
        {
            if (name != AtriumNames.SpeechService)
            {
                return;
            }

            File.ReadAllText(Path.Combine(_layout.Speech, "admin-token")).Length.ShouldBeGreaterThan(30);
            File.ReadAllText(Path.Combine(_layout.Speech, "clients")).ShouldStartWith("#");
            checkedAtStart = true;
        };

        await Run();

        checkedAtStart.ShouldBeTrue();
    }

    [Test]
    public async Task Admin_token_stays_out_of_the_service_environment_and_the_log()
    {
        await Run();

        var token = File.ReadAllText(Path.Combine(_layout.Speech, "admin-token"));
        _speech.LastBearer.ShouldBe(token);
        _services.Services[AtriumNames.SpeechService].Environment!.ShouldAllBe(line => !line.Contains(token));
        _log.Sink.AllText.ShouldNotContain(token);
    }

    [Test]
    public async Task Admin_token_acl_has_no_broad_group()
    {
        await Run();

        var spec = _acl.Calls.Single(call => call.Path == _layout.Speech).Spec;
        var everyone = spec.FullControlSids.Concat(spec.ModifySids).Concat(spec.ReadSids).Concat(spec.ListSids ?? []).ToList();
        everyone.ShouldNotContain(WellKnownSids.Users);
        everyone.ShouldNotContain(WellKnownSids.AuthenticatedUsers);
        spec.ReadSids.ShouldBe([SpeechServiceProvisioner.ServiceSid]);
        _acl.Calls.Single(call => call.Path == _layout.SttModels && call.Spec == SpeechServiceProvisioner.ModelsAcl).Spec.ModifySids
            .ShouldBe([SpeechServiceProvisioner.ServiceSid]);
    }

    [Test]
    public async Task Second_ensure_keeps_token_port_and_running_service()
    {
        await Run();
        var token = File.ReadAllText(Path.Combine(_layout.Speech, "admin-token"));
        _ports = new FakePortProbe(5575);
        _services.Log.Clear();

        await Run();

        File.ReadAllText(Path.Combine(_layout.Speech, "admin-token")).ShouldBe(token);
        Store().Read()!.Stt!.Port.ShouldBe(5575);
        _services.Log.ShouldNotContain("stop " + AtriumNames.SpeechService);
    }

    [Test]
    public async Task Relabel_renames_the_speech_service_and_a_plain_repair_keeps_its_names()
    {
        await Run();
        var german = _services.Services[AtriumNames.SpeechService].DisplayName;
        _ports = new FakePortProbe(5575);

        await Run("it", relabel: false);
        _services.Services[AtriumNames.SpeechService].DisplayName.ShouldBe(german);
        await Run("it", relabel: true);

        _services.Services[AtriumNames.SpeechService].DisplayName.ShouldNotBe(german);
    }

    [Test]
    public void Speech_folder_lies_below_the_data_root_beside_the_registry()
    {
        _layout.Speech.StartsWith(_layout.Root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase).ShouldBeTrue();
        _layout.SttModels.StartsWith(_layout.Root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase).ShouldBeTrue();
    }

    [Test]
    public async Task Recorded_port_taken_by_a_foreign_process_stops_ensure_with_port_problem()
    {
        await Run();
        _ports = new FakePortProbe(5575);
        _owners[5575] = "squatter.exe";

        var failure = await Should.ThrowAsync<AtriumToolException>(Run);

        failure.Code.ShouldBe(AtriumExitCode.PortProblem);
    }

    [Test]
    public async Task Changed_binary_path_restarts_the_speech_service()
    {
        await Run();
        var spec = _services.Services[AtriumNames.SpeechService];
        _services.Services[AtriumNames.SpeechService] = spec with { BinaryPathWithArgs = "\"C:\\old\\Klacks.Stt.exe\"" };
        _ports = new FakePortProbe(5575);
        _services.Log.Clear();

        await Run();

        _services.Log.Where(line => line.EndsWith(AtriumNames.SpeechService, StringComparison.Ordinal)).ShouldBe(["stop " + AtriumNames.SpeechService, "config " + AtriumNames.SpeechService, "start " + AtriumNames.SpeechService], ignoreOrder: false);
    }

    [Test]
    public async Task Speech_not_answering_health_exits_unhealthy()
    {
        _speech.Health = null;
        var provisioner = new SpeechServiceProvisioner(
            _layout, _services, _acl, _ports, _ => AtriumNames.SpeechService, _speech, DisplayNameTable.Load(), _log.Redactor, _log.For<EnsureSpeechTests>(),
            TimeSpan.FromMilliseconds(1));

        var failure = await Should.ThrowAsync<AtriumToolException>(() => provisioner.EnsureAsync(
            _layout.ProgramRoot("1.0.0"), new Atrium.Tool.Payload.PayloadStt("1.3.0", Commit), null, "de", false, CancellationToken.None));

        failure.Code.ShouldBe(AtriumExitCode.Unhealthy);
    }

    [Test]
    public async Task Foreign_listener_after_start_never_receives_the_admin_token()
    {
        _owners[5575] = "squatter.exe";
        _ports = new FakePortProbe();

        var failure = await Should.ThrowAsync<AtriumToolException>(Run);

        failure.Code.ShouldBe(AtriumExitCode.PortProblem);
        _speech.LastBearer.ShouldBeNull();
    }

    [Test]
    public async Task Version_from_the_listener_is_cleaned_before_the_message()
    {
        _speech.Version = "9.9.9\u001b[31m" + new string('x', 100);

        var failure = await Should.ThrowAsync<AtriumToolException>(Run);

        failure.Message.ShouldNotContain("\u001b");
        failure.Message.ShouldNotContain(new string('x', 41));
    }

    [Test]
    public async Task Busy_first_port_takes_the_next()
    {
        _ports = new FakePortProbe(5575);
        _owners[5575] = "other.exe";

        await Run();

        Store().Read()!.Stt!.Port.ShouldBe(5576);
    }

    [Test]
    public async Task Speech_answering_without_a_key_stops_ensure_before_the_registry()
    {
        _speech.WithoutKey = System.Net.HttpStatusCode.OK;

        var failure = await Should.ThrowAsync<AtriumToolException>(Run);

        failure.Code.ShouldBe(AtriumExitCode.Error);
        failure.Message.ShouldContain("not 401");
        File.Exists(_layout.RegistryFile).ShouldBeFalse();
    }

    [Test]
    public async Task Speech_of_another_version_stops_ensure()
    {
        _speech.Version = "1.2.0";

        var failure = await Should.ThrowAsync<AtriumToolException>(Run);

        failure.Message.ShouldContain("1.2.0");
        File.Exists(_layout.RegistryFile).ShouldBeFalse();
    }

    [Test]
    public async Task Payload_without_speech_leaves_no_speech_service()
    {
        await Run(withStt: false);

        _services.Services.ShouldNotContainKey(AtriumNames.SpeechService);
        Store().Read()!.Stt.ShouldBeNull();
    }

    private RegistryStore Store() => new(_layout.Root, _log.For<RegistryStore>());

    private Task<EnsureOutcome> Run() => Run(withStt: true);

    private Task<EnsureOutcome> Run(string language, bool relabel) => Run(withStt: true, language, relabel);

    private Task<EnsureOutcome> Run(bool withStt, string language = "de", bool relabel = false)
    {
        var payload = Path.Combine(_root, "payload-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(payload);
        FakePayload.Create(payload);
        if (withStt)
        {
            FakePayload.WritePe(Path.Combine(payload, "stt", "Klacks.Stt.exe"), FakePayload.X64);
            FakePayload.WriteManifest(payload, "win-x64", new JsonObject { ["version"] = "1.3.0", ["commit"] = Commit });
        }

        var platform = new EnsurePlatform(
            _services, _acl, new FakeArpEntryWriter(), new FakeTaskScheduler(), new FakeEventLogSource(), new FakeLegacyDetector(present: false), _ports, port => _owners.TryGetValue(port, out var owner) ? owner : AtriumNames.SpeechService, _speech, new FakeUrlSchemeWriter());
        var runner = new FakeProcessRunner { Behaviour = FakeInitdb };
        var service = new EnsureService(
            _layout,
            "win-x64",
            platform,
            new ClusterInitializer(runner, _acl, _log.Redactor, TimeProvider.System, _log.For<ClusterInitializer>(), "S-1-5-21-1-2-3-1001"),
            (_, _) => new FakePostgresAdmin(),
            new LinuxProvisioningLock(Path.Combine(_root, "test.lock")),
            Store(),
            DisplayNameTable.Load(),
            _log.Redactor,
            TextWriter.Null,
            _log.For<EnsureService>());
        return service.RunAsync(new EnsureOptions(payload, language, null, false, relabel), CancellationToken.None);
    }

    private static ProcessResult FakeInitdb(string fileName, IReadOnlyList<string> arguments)
    {
        var dataDir = arguments[arguments.ToList().IndexOf("-D") + 1];
        File.WriteAllText(Path.Combine(dataDir, "PG_VERSION"), "19\n");
        File.WriteAllText(Path.Combine(dataDir, "postgresql.conf"), "#port = 5432\n");
        File.WriteAllText(Path.Combine(dataDir, "pg_hba.conf"), string.Empty);
        return new ProcessResult(0, string.Empty, string.Empty);
    }
}

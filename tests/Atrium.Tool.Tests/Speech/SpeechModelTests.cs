// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Net;
using Atrium.Tool.Apps;
using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Logging;
using Atrium.Tool.Paths;
using Atrium.Tool.Registry;
using Atrium.Tool.Secrets;
using Atrium.Tool.Speech;
using Atrium.Tool.Tests.Ensure;
using Atrium.Tool.Tests.Logging;
using Atrium.Tool.Tests.Schema;
using Atrium.Tool.Tests.Support;
using Microsoft.Extensions.Logging.Abstractions;
using Shouldly;

namespace Atrium.Tool.Tests.Speech;

[TestFixture]
[Platform("Win")]
public class SpeechModelTests
{
    private const string Parakeet = AtriumNames.ParakeetModel;
    private const string Supertonic = AtriumNames.SupertonicModel;
    private const string Token = "admin-token-value";
    private const int Port = 5575;

    private string _root = null!;
    private WindowsAtriumLayout _layout = null!;
    private TestLog _log = null!;
    private RegistryStore _store = null!;
    private RecordingLock _provisioning = null!;
    private RecordingLock _models = null!;
    private FakeModelClient _client = null!;
    private FakeServiceManager _services = null!;
    private string? _listener;

    [SetUp]
    public void SetUp()
    {
        _root = Directory.CreateTempSubdirectory().FullName;
        _layout = new WindowsAtriumLayout(Path.Combine(_root, "data"), Path.Combine(_root, "program"));
        Directory.CreateDirectory(_layout.Speech);
        SecretFile.Write(Path.Combine(_layout.Speech, AtriumPaths.SpeechAdminTokenFile), Token);
        _log = new TestLog();
        _store = new RegistryStore(_layout.Root, _log.For<RegistryStore>());
        _provisioning = new RecordingLock(Path.Combine(_root, "provisioning.lock"));
        _models = new RecordingLock(Path.Combine(_root, "models.lock"));
        _client = new FakeModelClient(() => _provisioning.IsHeld);
        _services = new FakeServiceManager();
        _listener = AtriumNames.SpeechService;
        Save(("pennino", [Parakeet, Supertonic]), ("regista", [Parakeet]));
    }

    [TearDown]
    public void TearDown()
    {
        _log.Dispose();
        Directory.Delete(_root, true);
    }

    [Test]
    public async Task Install_runs_after_the_provisioning_lock_is_released_and_sends_the_admin_token()
    {
        await Installer().EnsureInstalledAsync([Parakeet, Supertonic], CancellationToken.None);

        _client.Calls.ShouldBe([Parakeet, Supertonic]);
        _client.Tokens.ShouldAllBe(token => token == Token);
        _client.ProvisioningHeldDuringCall.ShouldBeFalse();
        _models.IsHeld.ShouldBeFalse();
    }

    [Test]
    public async Task Foreign_listener_gets_no_token()
    {
        _listener = "evil.exe";

        var failure = await Should.ThrowAsync<AtriumToolException>(() => Installer().EnsureInstalledAsync([Parakeet], CancellationToken.None));

        failure.Code.ShouldBe(AtriumExitCode.PortProblem);
        _client.Calls.ShouldBeEmpty();
    }

    [Test]
    public async Task Failed_download_names_the_missing_model_with_exit_11_after_trying_all()
    {
        _client.Answers[Parakeet] = HttpStatusCode.BadGateway;

        var failure = await Should.ThrowAsync<AtriumToolException>(() => Installer().EnsureInstalledAsync([Parakeet, Supertonic], CancellationToken.None));

        failure.Code.ShouldBe(AtriumExitCode.ModelsNotInstalled);
        failure.Message.ShouldContain(Parakeet);
        failure.Message.ShouldNotContain(Supertonic);
        _client.Calls.ShouldBe([Parakeet, Supertonic]);
    }

    [Test]
    public async Task Failed_download_leaves_the_registration_intact()
    {
        _client.Answers[Parakeet] = null;

        await Should.ThrowAsync<AtriumToolException>(() => Installer().EnsureInstalledAsync([Parakeet], CancellationToken.None));

        _store.Read()!.Apps.Select(app => app.Id).ShouldBe(["pennino", "regista"]);
    }

    [Test]
    public async Task Unknown_model_is_a_usage_error_before_anything_is_sent()
    {
        var failure = await Should.ThrowAsync<AtriumToolException>(() => Installer().EnsureInstalledAsync(["../evil"], CancellationToken.None));

        failure.Code.ShouldBe(AtriumExitCode.Usage);
        _client.Calls.ShouldBeEmpty();
    }

    [Test]
    public void Model_kept_while_another_app_needs_it()
    {
        MakeModel(Parakeet);
        new ModelNeedsService(_provisioning, _store, NullLogger<ModelNeedsService>.Instance).Remove(AppId.Parse("pennino"), Parakeet);

        Remover().RemoveUnneeded([Parakeet]);

        Directory.Exists(ModelFolder(Parakeet)).ShouldBeTrue();
        _services.Log.ShouldBeEmpty();
    }

    [Test]
    public void Remove_deletes_the_unneeded_model_with_the_service_stopped_and_leaves_other_folders()
    {
        MakeModel(Parakeet);
        MakeModel(Supertonic);
        Directory.CreateDirectory(Path.Combine(_layout.SttModels, "hand-copied-other-model"));
        _services.CreateOrUpdate(new Atrium.Tool.Platform.Windows.ServiceSpec(AtriumNames.SpeechService, null, null, "stt", "svc"));
        _services.Log.Clear();
        _services.OnStop = _ => Directory.Exists(ModelFolder(Supertonic)).ShouldBeTrue();
        new ModelNeedsService(_provisioning, _store, NullLogger<ModelNeedsService>.Instance).Remove(AppId.Parse("pennino"), Supertonic);

        Remover().RemoveUnneeded([Supertonic]);

        Directory.Exists(ModelFolder(Supertonic)).ShouldBeFalse();
        Directory.Exists(Path.Combine(_layout.SttModels, ".download-tts")).ShouldBeFalse();
        Directory.Exists(ModelFolder(Parakeet)).ShouldBeTrue();
        Directory.Exists(Path.Combine(_layout.SttModels, "hand-copied-other-model")).ShouldBeTrue();
        _services.Log.ShouldBe(["stop " + AtriumNames.SpeechService, "start " + AtriumNames.SpeechService]);
    }

    [Test]
    public void Link_inside_a_model_is_removed_as_a_link_and_its_target_is_kept()
    {
        MakeModel(Supertonic);
        var target = Directory.CreateDirectory(Path.Combine(_root, "elsewhere")).FullName;
        File.WriteAllText(Path.Combine(target, "keep.txt"), "x");
        Junction(Path.Combine(ModelFolder(Supertonic), "link"), target);
        new ModelNeedsService(_provisioning, _store, NullLogger<ModelNeedsService>.Instance).Remove(AppId.Parse("pennino"), Supertonic);

        Remover().RemoveUnneeded([Supertonic]);

        File.Exists(Path.Combine(target, "keep.txt")).ShouldBeTrue();
        Directory.Exists(ModelFolder(Supertonic)).ShouldBeFalse();
    }

    [Test]
    public void Needs_add_and_remove_change_only_the_named_app()
    {
        var needs = new ModelNeedsService(_provisioning, _store, NullLogger<ModelNeedsService>.Instance);

        needs.Add(AppId.Parse("regista"), Supertonic);
        needs.Add(AppId.Parse("regista"), Supertonic);
        needs.Remove(AppId.Parse("pennino"), Parakeet);

        var apps = _store.Read()!.Apps;
        apps.Single(app => app.Id == "regista").Models.ShouldBe([Parakeet, Supertonic]);
        apps.Single(app => app.Id == "pennino").Models.ShouldBe([Supertonic]);
    }

    [Test]
    public void Needs_for_an_unregistered_app_or_unknown_model_are_refused()
    {
        var needs = new ModelNeedsService(_provisioning, _store, NullLogger<ModelNeedsService>.Instance);

        Should.Throw<AtriumToolException>(() => needs.Add(AppId.Parse("ghost"), Parakeet)).Code.ShouldBe(AtriumExitCode.Error);
        Should.Throw<AtriumToolException>(() => needs.Add(AppId.Parse("pennino"), "nope")).Code.ShouldBe(AtriumExitCode.Usage);
    }

    private static void Junction(string link, string target)
    {
        using var process = System.Diagnostics.Process.Start(
            new System.Diagnostics.ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{target}\"") { UseShellExecute = false, CreateNoWindow = true })!;
        process.WaitForExit();
    }

    private SpeechModelInstaller Installer() => new(
        _layout, _models, _provisioning, _store, _client, _ => _listener, new SecretRedactor(), NullLogger.Instance);

    private SpeechModelRemover Remover() => new(_layout, _models, _provisioning, _store, new WindowsSpeechServiceControl(_services), NullLogger.Instance);

    private string ModelFolder(string model) => Path.Combine(_layout.SttModels, SpeechModelCatalog.Folders(model)[0]);

    private void MakeModel(string model)
    {
        Directory.CreateDirectory(ModelFolder(model));
        File.WriteAllText(Path.Combine(ModelFolder(model), "tokens.txt"), "x");
        Directory.CreateDirectory(Path.Combine(_layout.SttModels, SpeechModelCatalog.Folders(model)[1]));
    }

    private void Save(params (string Id, string[] Models)[] apps)
    {
        var empty = RegistryJson.Parse(File.ReadAllText(SchemaFiles.SamplePath(SchemaFiles.RegistryEmpty)));
        _store.Write(empty with
        {
            Stt = new SttSection("1.3.0", Port, $"http://127.0.0.1:{Port}/"),
            Apps = apps.Select(app => new AppEntry(
                app.Id, null, "1.0.0", app.Id, app.Id, "svc", "acct", app.Id, app.Models, DateTimeOffset.UnixEpoch, "0.1.0")).ToList(),
        });
    }

    private sealed class FakeModelClient(Func<bool> provisioningHeld) : ISpeechModelClient
    {
        public List<string> Calls { get; } = [];

        public List<string> Tokens { get; } = [];

        public Dictionary<string, HttpStatusCode?> Answers { get; } = [];

        public bool ProvisioningHeldDuringCall { get; private set; }

        public Task<HttpStatusCode?> InstallAsync(Uri baseUrl, string adminToken, string model, CancellationToken cancellationToken)
        {
            Calls.Add(model);
            Tokens.Add(adminToken);
            ProvisioningHeldDuringCall |= provisioningHeld();
            return Task.FromResult(Answers.TryGetValue(model, out var answer) ? answer : HttpStatusCode.Created);
        }
    }
}

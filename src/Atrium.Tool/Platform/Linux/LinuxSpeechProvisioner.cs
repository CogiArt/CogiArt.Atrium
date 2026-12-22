// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Globalization;
using System.Net;
using System.Text;
using Atrium.Tool.Postgres;
using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Logging;
using Atrium.Tool.Paths;
using Atrium.Tool.Ports;
using Atrium.Tool.Processes;
using Atrium.Tool.Registry;
using Atrium.Tool.Secrets;
using Atrium.Tool.Speech;
using Microsoft.Extensions.Logging;

namespace Atrium.Tool.Platform.Linux;

/// <summary>
/// Sets up the speech service on Debian/Ubuntu: a system user without a login, the speech folder with the admin token and the client
/// key file (readable by the speech user only), the model folder owned by that user, the environment file with paths only, and the
/// systemd unit. It then waits for health, requires a 401 without a key and checks the version with the admin token before the
/// caller records the service in the registry.
/// </summary>
/// <param name="layout">Folders of this installation.</param>
/// <param name="systemd">Writes and starts the unit.</param>
/// <param name="runner">Runs useradd, id and chown.</param>
/// <param name="ports">Finds a free port.</param>
/// <param name="probe">Asks the speech service for health and version.</param>
/// <param name="redactor">Learns the admin token.</param>
/// <param name="logger">Progress log.</param>
/// <param name="healthTimeout">How long to wait for health; one minute by default.</param>
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class LinuxSpeechProvisioner(
    AtriumLayout layout,
    ISystemd systemd,
    IProcessRunner runner,
    IPortProbe ports,
    ISpeechProbe probe,
    SecretRedactor redactor,
    ILogger logger,
    TimeSpan? healthTimeout = null)
{
    public const string UnitName = AtriumNames.SpeechUnit + ".service";
    private const string Description = "Atrium Speech";
    private const string UrlsVariable = "ASPNETCORE_URLS=";
    private const string AdminKeyFileVariable = "Stt__ApiKeyFile=";
    private const string ClientKeyFileVariable = "Stt__ClientKeyFile=";
    private const string ModelDirectoryVariable = "Stt__ModelDirectory=";
    private const string IdleUnloadVariable = "Stt__IdleUnloadSeconds=";
    private const UnixFileMode SpeechFolderMode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute | UnixFileMode.GroupRead | UnixFileMode.GroupExecute;
    private const UnixFileMode SpeechFileMode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead;
    private const UnixFileMode AdminTokenMode = UnixFileMode.UserRead;
    private const UnixFileMode ModelsMode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
    private const UnixFileMode EnvironmentMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
    private static readonly TimeSpan CommandTimeout = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan HealthInterval = TimeSpan.FromMilliseconds(AtriumDefaults.SpeechHealthIntervalMilliseconds);

    public string AdminTokenFile => Path.Combine(layout.Speech, AtriumPaths.SpeechAdminTokenFile);

    public string ClientsFile => Path.Combine(layout.Speech, AtriumPaths.SpeechClientsFile);

    public async Task<SttSection> EnsureAsync(string sttExecutable, string version, SttSection? previous, CancellationToken cancellationToken)
    {
        EnsureUser();
        PrepareFolders();
        var token = PrepareFiles();
        var port = previous?.Port ?? PortAllocator.Allocate(AtriumDefaults.SpeechFirstPort, AtriumDefaults.SpeechPortSearchWidth, ports);
        var url = string.Create(CultureInfo.InvariantCulture, $"http://{AtriumDefaults.LoopbackAddress}:{port}/");
        WriteEnvironment(url);
        systemd.WriteUnit(UnitName, SystemdUnits.SpeechService(Description, sttExecutable, layout.Admin, layout.SttModels));
        systemd.Enable(UnitName);
        systemd.Start(UnitName);

        var baseUrl = new Uri(url);
        await WaitUntilHealthyAsync(baseUrl, cancellationToken).ConfigureAwait(false);
        var withoutKey = await probe.StatusAsync(new Uri(baseUrl, HttpSpeechProbe.VersionPath), null, cancellationToken).ConfigureAwait(false);
        if (withoutKey != HttpStatusCode.Unauthorized)
        {
            throw Fail($"{AtriumNames.SpeechService} answered a request without a key with {(withoutKey is { } code ? ((int)code).ToString(CultureInfo.InvariantCulture) : "nothing")}, not 401.");
        }

        var running = await probe.VersionAsync(baseUrl, token, cancellationToken).ConfigureAwait(false);
        if (!string.Equals(running, version, StringComparison.Ordinal))
        {
            throw Fail($"{AtriumNames.SpeechService} reports a different version than the payload ({version}).");
        }

        logger.LogInformation("{Service} {Version} runs on port {Port}.", AtriumNames.SpeechService, version, port);
        return new SttSection(version, port, url);
    }

    private void EnsureUser()
    {
        try
        {
            runner.Run("id", ["-u", AtriumNames.SpeechUser], CommandTimeout);
        }
        catch (AtriumToolException)
        {
            runner.Run("useradd", ["--system", "--user-group", "--no-create-home", "--shell", "/usr/sbin/nologin", AtriumNames.SpeechUser], CommandTimeout);
        }
    }

    private void PrepareFolders()
    {
        Directory.CreateDirectory(layout.Speech);
        File.SetUnixFileMode(layout.Speech, SpeechFolderMode);
        runner.Run("chown", ["root:" + AtriumNames.SpeechUser, layout.Speech], CommandTimeout);
        Directory.CreateDirectory(layout.SttModels);
        File.SetUnixFileMode(layout.SttModels, ModelsMode);
        runner.Run("chown", [AtriumNames.SpeechUser + ":" + AtriumNames.SpeechUser, layout.SttModels], CommandTimeout);
    }

    private string PrepareFiles()
    {
        if (!File.Exists(AdminTokenFile))
        {
            SecretFile.Write(AdminTokenFile, PasswordGenerator.New(redactor));
        }

        var token = SecretFile.Read(AdminTokenFile);
        redactor.Register(token);
        var clientsAcl = new SpeechUnixAclWriter(runner);
        AtomicFile.Write(
            ClientsFile,
            Encoding.UTF8.GetBytes(Speech.SpeechServiceProvisioner.ClientsHeader),
            overwrite: false,
            partial => clientsAcl.SetExclusiveFile(partial, Speech.SpeechServiceProvisioner.SpeechFolderAcl));
        File.SetUnixFileMode(AdminTokenFile, AdminTokenMode);
        runner.Run("chown", [AtriumNames.SpeechUser + ":" + AtriumNames.SpeechUser, AdminTokenFile], CommandTimeout);
        File.SetUnixFileMode(ClientsFile, SpeechFileMode);
        runner.Run("chown", ["root:" + AtriumNames.SpeechUser, ClientsFile], CommandTimeout);

        return token;
    }

    private void WriteEnvironment(string url)
    {
        var lines = new[]
        {
            UrlsVariable + url.TrimEnd('/'),
            AdminKeyFileVariable + AdminTokenFile,
            ClientKeyFileVariable + ClientsFile,
            ModelDirectoryVariable + layout.SttModels,
            IdleUnloadVariable + AtriumDefaults.SttIdleUnloadSeconds.ToString(CultureInfo.InvariantCulture),
        };
        var path = Path.Combine(layout.Admin, SystemdUnits.SpeechEnvironmentFile);
        File.WriteAllText(path, string.Join('\n', lines) + "\n", new UTF8Encoding(false));
        File.SetUnixFileMode(path, EnvironmentMode);
    }

    private async Task WaitUntilHealthyAsync(Uri baseUrl, CancellationToken cancellationToken)
    {
        var health = new Uri(baseUrl, HttpSpeechProbe.HealthPath);
        var timeout = healthTimeout ?? TimeSpan.FromSeconds(AtriumDefaults.SpeechHealthTimeoutSeconds);
        var deadline = DateTime.UtcNow + timeout;
        while (await probe.StatusAsync(health, null, cancellationToken).ConfigureAwait(false) != HttpStatusCode.OK)
        {
            if (DateTime.UtcNow > deadline)
            {
                throw new AtriumToolException(AtriumExitCode.Unhealthy, $"{AtriumNames.SpeechService} did not answer {health} within {timeout.TotalSeconds.ToString(CultureInfo.InvariantCulture)} seconds; ensure stopped before writing the registry.");
            }

            await Task.Delay(HealthInterval, cancellationToken).ConfigureAwait(false);
        }
    }

    private static AtriumToolException Fail(string message) => new(AtriumExitCode.Error, message + " Ensure stopped before writing the registry.");
}

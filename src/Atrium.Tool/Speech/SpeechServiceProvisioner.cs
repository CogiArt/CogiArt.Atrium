// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Globalization;
using System.Net;
using System.Text;
using Atrium.Tool.Apps;
using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Localization;
using Atrium.Tool.Logging;
using Atrium.Tool.Paths;
using Atrium.Tool.Payload;
using Atrium.Tool.Platform.Windows;
using Atrium.Tool.Ports;
using Atrium.Tool.Postgres;
using Atrium.Tool.Registry;
using Atrium.Tool.Secrets;
using Microsoft.Extensions.Logging;

namespace Atrium.Tool.Speech;

/// <summary>
/// Sets up AtriumSpeech during ensure: the speech folder (admins full, the speech account read, nothing for Users) with the admin token
/// and the client key file, both written before the service is configured, Modify on the models folder for the speech account, the port
/// (kept, or the first free one of 5575-5579), the service as NT SERVICE\AtriumSpeech whose environment names only paths and the URL,
/// and the proof that it runs the payload's version and refuses a request without a key; the admin token is sent only after the port's
/// listener is the speech executable of the program folder, and the models folder gets its rights only when it holds no junction or link. A failure stops ensure (exit 1).
/// </summary>
/// <param name="layout">Folders of this installation.</param>
/// <param name="services">Windows services.</param>
/// <param name="acl">Folder ACLs.</param>
/// <param name="ports">Whether a port is free.</param>
/// <param name="portOwner">Name of the service or process listening on a port.</param>
/// <param name="probe">HTTP checks against the running service.</param>
/// <param name="displayNames">Localised service names.</param>
/// <param name="redactor">Receives the admin token.</param>
/// <param name="logger">Progress log (redacted).</param>
/// <param name="healthTimeout">How long to wait for /health; the default of AtriumDefaults when null.</param>
public sealed class SpeechServiceProvisioner(
    AtriumLayout layout,
    IServiceManager services,
    IAclWriter acl,
    IPortProbe ports,
    Func<int, string?> portOwner,
    ISpeechProbe probe,
    DisplayNameTable displayNames,
    SecretRedactor redactor,
    ILogger logger,
    TimeSpan? healthTimeout = null)
{
    public const string ClientsHeader = "# Atrium speech clients: <app> <sha256 of its key>. Written by atrium; do not edit.\n";
    private const string ServiceAccountPrefix = @"NT SERVICE\";
    private const string UrlsVariable = "ASPNETCORE_URLS=";
    private const string AdminKeyFileVariable = "Stt__ApiKeyFile=";
    private const string ClientKeyFileVariable = "Stt__ClientKeyFile=";
    private const string ModelDirectoryVariable = "Stt__ModelDirectory=";
    private const string IdleUnloadVariable = "Stt__IdleUnloadSeconds=";
    private const char UrlSeparator = '/';
    private const int PrintableLimit = 40;
    private static readonly TimeSpan ServiceTimeout = TimeSpan.FromMinutes(AtriumDefaults.ServiceTimeoutMinutes);
    private static readonly TimeSpan DefaultHealthTimeout = TimeSpan.FromSeconds(AtriumDefaults.SpeechHealthTimeoutSeconds);
    private static readonly TimeSpan HealthInterval = TimeSpan.FromMilliseconds(AtriumDefaults.SpeechHealthIntervalMilliseconds);

    public static readonly string ServiceSid = ServiceAccountSid.VirtualServiceSid(AtriumNames.SpeechService);

    public static readonly AclSpec SpeechFolderAcl = new(
        [WellKnownSids.LocalSystem, WellKnownSids.Administrators], [], [ServiceSid], WellKnownSids.Administrators);

    public static readonly AclSpec ModelsAcl = new(
        [WellKnownSids.LocalSystem, WellKnownSids.Administrators], [ServiceSid], [], WellKnownSids.Administrators);

    public string AdminTokenFile => Path.Combine(layout.Speech, AtriumPaths.SpeechAdminTokenFile);

    public string ClientsFile => Path.Combine(layout.Speech, AtriumPaths.SpeechClientsFile);

    public async Task<SttSection> EnsureAsync(string versionDir, PayloadStt stt, SttSection? previous, string? language, bool relabel, CancellationToken cancellationToken)
    {
        PrepareFolders();
        var token = PrepareFiles();
        var port = previous is { Port: var recorded }
            ? PortAllocator.Keep(recorded, ports, portOwner, AtriumNames.SpeechService)
            : PortAllocator.Allocate(AtriumDefaults.SpeechFirstPort, AtriumDefaults.SpeechPortSearchWidth, ports);
        var url = string.Create(CultureInfo.InvariantCulture, $"http://{AtriumDefaults.LoopbackAddress}:{port}/");
        ConfigureService(versionDir, port, url, previous, language, relabel);

        var baseUrl = new Uri(url);
        await WaitUntilHealthyAsync(baseUrl, cancellationToken).ConfigureAwait(false);
        var withoutKey = await probe.StatusAsync(new Uri(baseUrl, HttpSpeechProbe.VersionPath), null, cancellationToken).ConfigureAwait(false);
        if (withoutKey != HttpStatusCode.Unauthorized)
        {
            throw Fail($"{AtriumNames.SpeechService} answered a request without a key with {(withoutKey is { } code ? ((int)code).ToString(CultureInfo.InvariantCulture) : "nothing")}, not 401.");
        }

        var listener = portOwner(port);
        if (!string.Equals(listener, AtriumNames.SpeechService, StringComparison.Ordinal))
        {
            throw new AtriumToolException(
                AtriumExitCode.PortProblem, $"Port {port} is held by {Printable(listener)}, not by {AtriumNames.SpeechService}; the admin token was not sent.");
        }

        var running = await probe.VersionAsync(baseUrl, token, cancellationToken).ConfigureAwait(false);
        if (!string.Equals(running, stt.Version, StringComparison.Ordinal))
        {
            throw Fail($"{AtriumNames.SpeechService} reports version {Printable(running)}, the payload brings {stt.Version}.");
        }

        logger.LogInformation("{Service} {Version} runs on port {Port}.", AtriumNames.SpeechService, stt.Version, port);
        return new SttSection(stt.Version, port, url);
    }

    private void PrepareFolders()
    {
        acl.SetExclusive(layout.Speech, SpeechFolderAcl);
        RefuseReparsePoints(layout.SttModels);
        acl.SetExclusive(layout.SttModels, ModelsAcl);
    }

    private static void RefuseReparsePoints(string folder)
    {
        PathGuard.EnsureNoReparsePoint(folder);
        if (!Directory.Exists(folder))
        {
            return;
        }

        foreach (var entry in new DirectoryInfo(folder).EnumerateFileSystemInfos())
        {
            if (entry.Attributes.HasFlag(FileAttributes.ReparsePoint))
            {
                throw new AtriumToolException(
                    AtriumExitCode.Error, $"{entry.FullName} is a junction or link inside the models folder; Atrium does not change its rights. Nothing was changed.");
            }

            if (entry is DirectoryInfo child)
            {
                RefuseReparsePoints(child.FullName);
            }
        }
    }

    private static string Printable(string? text)
    {
        if (text is null)
        {
            return "nothing";
        }

        var clean = new string(text.Where(character => !char.IsControl(character)).Take(PrintableLimit).ToArray());
        return "'" + clean + "'";
    }

    private string PrepareFiles()
    {
        if (!File.Exists(AdminTokenFile))
        {
            SecretFile.Write(AdminTokenFile, PasswordGenerator.New(redactor));
        }

        var token = SecretFile.Read(AdminTokenFile);
        redactor.Register(token);
        AtomicFile.Write(ClientsFile, Encoding.UTF8.GetBytes(ClientsHeader), overwrite: false);
        acl.SetExclusiveFile(AdminTokenFile, SpeechFolderAcl);
        acl.SetExclusiveFile(ClientsFile, SpeechFolderAcl);
        return token;
    }

    private void ConfigureService(string versionDir, int port, string url, SttSection? previous, string? language, bool relabel)
    {
        var binaryPath = $"\"{Path.Combine(versionDir, AtriumDefaults.SttPayloadFolder, ForeignServiceNames.SpeechExecutable)}\"";
        var exists = services.Exists(AtriumNames.SpeechService);
        var names = !exists || relabel ? displayNames.For(language) : null;
        var moved = previous is not null && previous.Port != port;
        if (exists && (moved || !string.Equals(services.BinaryPath(AtriumNames.SpeechService), binaryPath, StringComparison.OrdinalIgnoreCase)))
        {
            services.Stop(AtriumNames.SpeechService, ServiceTimeout);
        }

        IReadOnlyList<string> environment =
        [
            UrlsVariable + url.TrimEnd(UrlSeparator),
            AdminKeyFileVariable + AdminTokenFile,
            ClientKeyFileVariable + ClientsFile,
            ModelDirectoryVariable + layout.SttModels,
            IdleUnloadVariable + AtriumDefaults.SttIdleUnloadSeconds.ToString(CultureInfo.InvariantCulture),
        ];
        services.CreateOrUpdate(new ServiceSpec(
            AtriumNames.SpeechService, names?.Speech, names?.SpeechDescription, binaryPath, ServiceAccountPrefix + AtriumNames.SpeechService, environment));
        services.Start(AtriumNames.SpeechService, ServiceTimeout);
    }

    private async Task WaitUntilHealthyAsync(Uri baseUrl, CancellationToken cancellationToken)
    {
        var health = new Uri(baseUrl, HttpSpeechProbe.HealthPath);
        var timeout = healthTimeout ?? DefaultHealthTimeout;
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

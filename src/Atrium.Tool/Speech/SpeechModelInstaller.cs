// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Globalization;
using System.Net;
using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Ensure;
using Atrium.Tool.Locking;
using Atrium.Tool.Logging;
using Atrium.Tool.Paths;
using Atrium.Tool.Registry;
using Atrium.Tool.Secrets;
using Microsoft.Extensions.Logging;

namespace Atrium.Tool.Speech;

/// <summary>
/// Installs speech models through the running service, under the models lock and never during the download while the provisioning lock is held (it is taken only to read the registry), so other
/// installers do not wait for a download of several hundred megabytes. The registry, port and admin token are read again here; the
/// admin token is sent only when the port's listener is AtriumSpeech. A model the service already has costs nothing (it answers 200).
/// Failures are collected: every model is tried, then one exception (exit 11) names those that are missing.
/// </summary>
/// <param name="layout">Folders of this installation.</param>
/// <param name="modelsLock">Serialises model downloads and deletions on this machine.</param>
/// <param name="provisioningLock">Held only while the registry is read.</param>
/// <param name="store">The registry.</param>
/// <param name="client">Install calls to the speech service.</param>
/// <param name="portOwner">Name of the service or process listening on a port.</param>
/// <param name="redactor">Receives the admin token.</param>
/// <param name="logger">Progress log.</param>
public sealed class SpeechModelInstaller(
    AtriumLayout layout,
    IProvisioningLock modelsLock,
    IProvisioningLock provisioningLock,
    IRegistryStore store,
    ISpeechModelClient client,
    Func<int, string?> portOwner,
    SecretRedactor redactor,
    ILogger logger)
{
    private static readonly TimeSpan Heartbeat = TimeSpan.FromSeconds(AtriumDefaults.ModelProgressSeconds);

    public async Task EnsureInstalledAsync(IReadOnlyList<string> models, CancellationToken cancellationToken)
    {
        foreach (var model in models)
        {
            SpeechModelCatalog.RequireKnown(model);
        }

        using var held = modelsLock.Acquire(TimeSpan.FromMinutes(AtriumDefaults.ModelsLockWaitMinutes));
        var stt = ReadSpeechSection();
        if (stt is null)
        {
            throw new AtriumToolException(AtriumExitCode.ModelsNotInstalled, "The speech service is not installed; run atrium ensure first.");
        }

        var listener = portOwner(stt.Port);
        if (!string.Equals(listener, AtriumNames.SpeechService, StringComparison.Ordinal))
        {
            throw new AtriumToolException(
                AtriumExitCode.PortProblem, $"Port {stt.Port} is not held by {AtriumNames.SpeechService}; the admin token was not sent.");
        }

        var token = SecretFile.Read(Path.Combine(layout.Speech, AtriumPaths.SpeechAdminTokenFile));
        redactor.Register(token);
        var baseUrl = new Uri(string.Create(CultureInfo.InvariantCulture, $"http://{AtriumDefaults.LoopbackAddress}:{stt.Port}/"));
        var missing = new List<string>();
        foreach (var model in models)
        {
            if (!await InstallOneAsync(baseUrl, token, model, cancellationToken).ConfigureAwait(false))
            {
                missing.Add(model);
            }
        }

        if (missing.Count > 0)
        {
            throw new AtriumToolException(
                AtriumExitCode.ModelsNotInstalled,
                $"Not installed: {string.Join(", ", missing)}. The app stays registered; repeat register-app or run atrium models add once the download works.");
        }
    }

    private SttSection? ReadSpeechSection()
    {
        using var held = provisioningLock.Acquire(TimeSpan.FromMinutes(AtriumDefaults.LockWaitMinutes));
        var registry = store.Read();
        RegistryGuard.RefuseIfReadFromBackup(store);
        return registry is { Removed: false, Stt: { } section } ? section : null;
    }

    private async Task<bool> InstallOneAsync(Uri baseUrl, string token, string model, CancellationToken cancellationToken)
    {
        logger.LogInformation("Installing speech model {Model}; this downloads several hundred megabytes.", model);
        var started = DateTime.UtcNow;
        using var done = new CancellationTokenSource();
        var progress = ReportProgressAsync(model, started, done.Token);
        HttpStatusCode? status;
        try
        {
            status = await client.InstallAsync(baseUrl, token, model, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            await done.CancelAsync().ConfigureAwait(false);
            await progress.ConfigureAwait(false);
        }

        var ok = status is HttpStatusCode.OK or HttpStatusCode.Created;
        if (ok)
        {
            logger.LogInformation("Speech model {Model} is installed ({Status}).", model, (int)status!.Value);
        }
        else
        {
            logger.LogWarning(
                "Speech model {Model} was not installed: {Answer}.", model, status is { } code ? ((int)code).ToString(CultureInfo.InvariantCulture) : "no answer");
        }

        return ok;
    }

    private async Task ReportProgressAsync(string model, DateTime started, CancellationToken stop)
    {
        using var timer = new PeriodicTimer(Heartbeat);
        try
        {
            while (await timer.WaitForNextTickAsync(stop).ConfigureAwait(false))
            {
                logger.LogInformation("Still installing {Model}: {Seconds} seconds so far.", model, (int)(DateTime.UtcNow - started).TotalSeconds);
            }
        }
        catch (OperationCanceledException)
        {
        }
    }
}

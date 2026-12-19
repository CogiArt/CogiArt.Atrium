// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Globalization;
using System.Net;
using System.Runtime.Versioning;
using Atrium.Tool.Constants;
using Atrium.Tool.Logging;
using Atrium.Tool.Paths;
using Atrium.Tool.Platform.Windows;
using Atrium.Tool.Registry;
using Atrium.Tool.Speech;
using Microsoft.Extensions.Logging;

namespace Atrium.Tool.Status;

/// <summary>
/// Runs atrium status on Windows: the public form for any user, the full form only elevated. Exit 8 when PostgreSQL does not answer.
/// </summary>
[SupportedOSPlatform("windows")]
public static class WindowsStatusComposition
{
    private const string FullStatusCommand = "atrium status (without --public)";

    public static int Run(StatusOptions options, AtriumLog log, TextWriter output)
    {
        if (!options.PublicOnly)
        {
            Elevation.Require(FullStatusCommand);
        }

        var layout = WindowsLayoutResolver.Current();
        var store = new RegistryStore(layout.Root, new AtriumLoggerFactory(log).CreateLogger<RegistryStore>());
        var report = new StatusService(store, PostgresWireProbe.Answers, TimeProvider.System, SpeechAnswers, () => InstalledModels(layout)).Report(options.PublicOnly);
        output.WriteLine(options.Json ? StatusPrinter.Json(report) : StatusPrinter.Table(report));
        return (int)StatusService.ExitCodeOf(report);
    }

    private static bool SpeechAnswers(int port) =>
        new HttpSpeechProbe().StatusAsync(new Uri(string.Create(CultureInfo.InvariantCulture, $"http://{AtriumDefaults.LoopbackAddress}:{port}/{HttpSpeechProbe.HealthPath}")), null, CancellationToken.None)
            .GetAwaiter().GetResult() == HttpStatusCode.OK;

    private static IReadOnlyList<string> InstalledModels(AtriumLayout layout) =>
        [.. SpeechModelCatalog.Ids.Where(model => Directory.Exists(Path.Combine(layout.SttModels, SpeechModelCatalog.Folders(model)[0])))];
}

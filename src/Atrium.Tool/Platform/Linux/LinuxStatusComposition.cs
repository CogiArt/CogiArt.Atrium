// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Runtime.Versioning;
using Atrium.Tool.Constants;
using Atrium.Tool.Logging;
using Atrium.Tool.Status;
using Atrium.Tool.Paths;
using Atrium.Tool.Platform.Linux;
using Atrium.Tool.Registry;
using Atrium.Tool.Speech;
using Microsoft.Extensions.Logging;

namespace Atrium.Tool.Platform.Linux;

/// <summary>
/// Runs atrium status on Debian/Ubuntu. PostgreSQL counts as answering when its socket accepts a connection, which any user can
/// check without being mapped to a role. The full form reads the same registry; the speech service is not part of the Linux
/// install yet, so its fields stay empty.
/// </summary>
[UnsupportedOSPlatform("windows")]
public static class LinuxStatusComposition
{
    public static int Run(StatusOptions options, AtriumLog log, TextWriter output)
    {
        var layout = LinuxAtriumLayout.Production();
        var store = new RegistryStore(layout.Root, new AtriumLoggerFactory(log).CreateLogger<RegistryStore>());
        var report = new StatusService(store, SocketAnswers, TimeProvider.System, SpeechAnswers, () => InstalledModels(layout)).Report(options.PublicOnly);
        output.WriteLine(options.Json ? StatusPrinter.Json(report) : StatusPrinter.Table(report));
        return (int)StatusService.ExitCodeOf(report);
    }

    private static bool SpeechAnswers(int port) =>
        new HttpSpeechProbe().StatusAsync(new Uri(string.Create(CultureInfo.InvariantCulture, $"http://{AtriumDefaults.LoopbackAddress}:{port}/{HttpSpeechProbe.HealthPath}")), null, CancellationToken.None)
            .GetAwaiter().GetResult() == HttpStatusCode.OK;

    private static IReadOnlyList<string> InstalledModels(AtriumLayout layout) =>
        [.. SpeechModelCatalog.Ids.Where(model => Directory.Exists(Path.Combine(layout.SttModels, SpeechModelCatalog.Folders(model)[0])))];

    private static bool SocketAnswers(int port)
    {
        try
        {
            using var socket = new Socket(AddressFamily.Unix, SocketType.Stream, ProtocolType.Unspecified);
            socket.Connect(new UnixDomainSocketEndPoint(Path.Combine(LinuxPostgresConf.SocketFolder, ".s.PGSQL." + port)));
            return true;
        }
        catch (SocketException)
        {
            return false;
        }
    }
}

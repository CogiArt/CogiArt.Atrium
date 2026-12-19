// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Globalization;
using Atrium.Tool.Constants;

namespace Atrium.Tool.Ports;

/// <summary>
/// Names who listens on a port: an Atrium service when every listener is its executable below the Atrium program folder (postgres.exe
/// for AtriumPostgres, whose service process is pg_ctl and the listener its postgres child; the speech executable for AtriumSpeech), otherwise the file name of the first foreign listener, or
/// "process &lt;id&gt;" when its image cannot be read; null when nobody listens.
/// </summary>
/// <param name="listeners">Process ids listening on a port.</param>
/// <param name="imagePathOf">Full path of a process image, or null when unreadable.</param>
/// <param name="programBase">Atrium program folder (writable by administrators only).</param>
public sealed class PortOwner(Func<int, IReadOnlyList<int>> listeners, Func<int, string?> imagePathOf, string programBase)
{
    private const string PostgresExecutable = "postgres.exe";
    private static readonly Dictionary<string, string> ServiceOfExecutable = new(StringComparer.OrdinalIgnoreCase)
    {
        [PostgresExecutable] = AtriumNames.PostgresService,
        [ForeignServiceNames.SpeechExecutable] = AtriumNames.SpeechService,
    };
    private const string UnknownProcess = "process ";
    private const char WindowsSeparator = '\\';

    public string? Of(int port)
    {
        var pids = listeners(port);
        if (pids.Count == 0)
        {
            return null;
        }

        var programPrefix = programBase.TrimEnd(WindowsSeparator) + WindowsSeparator;
        string? service = null;
        foreach (var pid in pids)
        {
            var image = imagePathOf(pid);
            if (image is null)
            {
                return UnknownProcess + pid.ToString(CultureInfo.InvariantCulture);
            }

            var fileName = image[(image.LastIndexOf(WindowsSeparator) + 1)..];
            if (!image.StartsWith(programPrefix, StringComparison.OrdinalIgnoreCase) || !ServiceOfExecutable.TryGetValue(fileName, out var listener)
                || (service is not null && !string.Equals(service, listener, StringComparison.Ordinal)))
            {
                return fileName;
            }

            service = listener;
        }

        return service;
    }
}

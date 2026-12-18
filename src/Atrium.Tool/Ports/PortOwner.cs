// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Globalization;
using Atrium.Tool.Constants;

namespace Atrium.Tool.Ports;

/// <summary>
/// Names who listens on a port: the Atrium PostgreSQL service when every listener is a postgres.exe below the Atrium program folder
/// (the service process is pg_ctl, the listener its postgres child), otherwise the file name of the first foreign listener, or
/// "process &lt;id&gt;" when its image cannot be read; null when nobody listens.
/// </summary>
/// <param name="listeners">Process ids listening on a port.</param>
/// <param name="imagePathOf">Full path of a process image, or null when unreadable.</param>
/// <param name="programBase">Atrium program folder (writable by administrators only).</param>
public sealed class PortOwner(Func<int, IReadOnlyList<int>> listeners, Func<int, string?> imagePathOf, string programBase)
{
    private const string PostgresExecutable = "postgres.exe";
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
        foreach (var pid in pids)
        {
            var image = imagePathOf(pid);
            if (image is null)
            {
                return UnknownProcess + pid.ToString(CultureInfo.InvariantCulture);
            }

            var fileName = image[(image.LastIndexOf(WindowsSeparator) + 1)..];
            var ours = image.StartsWith(programPrefix, StringComparison.OrdinalIgnoreCase)
                && string.Equals(fileName, PostgresExecutable, StringComparison.OrdinalIgnoreCase);
            if (!ours)
            {
                return fileName;
            }
        }

        return AtriumNames.PostgresService;
    }
}

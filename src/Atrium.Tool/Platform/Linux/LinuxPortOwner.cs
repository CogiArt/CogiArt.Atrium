// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Text.RegularExpressions;
using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Processes;

namespace Atrium.Tool.Platform.Linux;

/// <summary>
/// Names the owner of a loopback port on Linux: the speech service when the process that listens is the main process of the
/// atrium-speech unit, otherwise the process id of whoever holds the port.
/// </summary>
/// <param name="runner">Runs ss and systemctl.</param>
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed partial class LinuxPortOwner(IProcessRunner runner)
{
    private static readonly TimeSpan CommandTimeout = TimeSpan.FromMinutes(1);

    public string? Of(int port)
    {
        var listeners = runner.Run("ss", ["-H", "-ltnp", $"sport = :{port}"], CommandTimeout).Output;
        var pids = ProcessId().Matches(listeners).Select(match => match.Groups[1].Value).Distinct(StringComparer.Ordinal).ToList();
        if (pids.Count == 0)
        {
            return null;
        }

        var main = MainProcessId();
        return pids.All(pid => string.Equals(pid, main, StringComparison.Ordinal)) ? AtriumNames.SpeechService : "process " + string.Join(", ", pids);
    }

    private string MainProcessId()
    {
        try
        {
            return runner.Run("systemctl", ["show", "--property=MainPID", "--value", LinuxSpeechProvisioner.UnitName], CommandTimeout).Output.Trim();
        }
        catch (AtriumToolException)
        {
            return string.Empty;
        }
    }

    [GeneratedRegex(@"pid=(\d+)", RegexOptions.CultureInvariant)]
    private static partial Regex ProcessId();
}

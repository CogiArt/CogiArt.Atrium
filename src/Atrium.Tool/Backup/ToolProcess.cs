// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Diagnostics;
using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Processes;
using Microsoft.Extensions.Logging;

namespace Atrium.Tool.Backup;

/// <summary>
/// Runs a PostgreSQL client tool whose output goes to a file or a pipe of its own, so only standard error is captured, drained while the
/// tool runs (a full pipe would block it). A secret goes in through an environment variable, never an argument. A non-zero exit, a
/// timeout or a cancel throws; the tool tree is killed in the last two cases.
/// </summary>
/// <param name="logger">Receives the call (without the environment) and the exit code.</param>
public sealed class ToolProcess(ILogger<ToolProcess> logger)
{
    public async Task<ProcessResult> RunAsync(
        string fileName, IReadOnlyList<string> arguments, IReadOnlyDictionary<string, string> environment, TimeSpan timeout, CancellationToken cancellationToken)
    {
        var start = new ProcessStartInfo(fileName) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        foreach (var (name, value) in environment)
        {
            start.Environment[name] = value;
        }

        var tool = Path.GetFileName(fileName);
        logger.LogInformation("Running {Program} {Arguments}", tool, string.Join(' ', arguments));
        using var process = Process.Start(start) ?? throw new AtriumToolException(AtriumExitCode.Error, $"{tool} could not be started.");
        var output = process.StandardOutput.ReadToEndAsync(CancellationToken.None);
        var error = process.StandardError.ReadToEndAsync(CancellationToken.None);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(timeout);
        try
        {
            await process.WaitForExitAsync(limit.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync(CancellationToken.None).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            throw new AtriumToolException(AtriumExitCode.Error, $"{tool} did not finish within {timeout}.");
        }

        var result = new ProcessResult(process.ExitCode, ToolText.Clean(await output.ConfigureAwait(false)), ToolText.Clean(await error.ConfigureAwait(false)));
        logger.LogInformation("{Program} exited with {ExitCode}: {Error}", tool, result.ExitCode, result.Error);
        return result.ExitCode == 0
            ? result
            : throw new AtriumToolException(AtriumExitCode.Error, $"{tool} failed with exit code {result.ExitCode}: {result.Error.Trim()}");
    }
}

// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Diagnostics;
using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Microsoft.Extensions.Logging;

namespace Atrium.Tool.Processes;

/// <summary>
/// Runs a program with an argument list (no shell, no quoting of a command line), logs the call and its output through the
/// redacting logger, kills it after the timeout and turns a non-zero exit code into exit 1. Secrets never go into arguments; callers
/// pass them in files.
/// </summary>
/// <param name="logger">Receives the call, the output and failures (redacted).</param>
public sealed class ProcessRunner(ILogger<ProcessRunner> logger) : IProcessRunner
{
    public ProcessResult Run(string fileName, IReadOnlyList<string> arguments, TimeSpan timeout)
    {
        var start = new ProcessStartInfo(fileName)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
        foreach (var argument in arguments)
        {
            start.ArgumentList.Add(argument);
        }

        logger.LogInformation("Running {Program} {Arguments}", fileName, string.Join(' ', arguments));
        using var process = Process.Start(start) ?? throw new AtriumToolException(AtriumExitCode.Error, $"{fileName} could not be started.");
        var output = process.StandardOutput.ReadToEndAsync();
        var error = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(timeout))
        {
            process.Kill(entireProcessTree: true);
            throw new AtriumToolException(AtriumExitCode.Error, $"{Path.GetFileName(fileName)} did not finish within {timeout}.");
        }

        process.WaitForExit();
        var result = new ProcessResult(process.ExitCode, output.GetAwaiter().GetResult(), error.GetAwaiter().GetResult());
        logger.LogInformation("{Program} exited with {ExitCode}: {Output} {Error}", Path.GetFileName(fileName), result.ExitCode, result.Output, result.Error);
        if (result.ExitCode != 0)
        {
            throw new AtriumToolException(
                AtriumExitCode.Error, $"{Path.GetFileName(fileName)} failed with exit code {result.ExitCode}: {result.Error.Trim()}");
        }

        return result;
    }
}

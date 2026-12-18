// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Logging;
using Microsoft.Extensions.Logging;

namespace Atrium.Tool;

/// <summary>
/// Entry point of the atrium provisioning tool: runs the command and turns every failure into an exit code, a tool failure into its
/// own code and any other error into exit 1, both written through the redacting logger so no secret reaches standard error.
/// </summary>
/// <param name="args">Command-line arguments of the tool.</param>
public static class Program
{
    private const string UsageText = "Usage: atrium <command> [options]";
    private const string UnhandledErrorText = "Unhandled error; nothing further was done.";

    public static int Main(string[] args) => Run(args, Console.Error, Dispatch);

    public static int Run(string[] args, TextWriter error, Func<string[], AtriumLog, int> dispatch)
    {
        using var log = new AtriumLog(new SecretRedactor(), [new TextWriterLogSink(error)], TimeProvider.System);
        var logger = log.CreateLogger(typeof(Program).FullName!);
        try
        {
            return dispatch(args, log);
        }
        catch (AtriumToolException failure)
        {
            logger.LogError("{Message}", failure.Message);
            return (int)failure.Code;
        }
        catch (Exception failure)
        {
            logger.LogCritical(failure, UnhandledErrorText);
            return (int)AtriumExitCode.Error;
        }
    }

    private static int Dispatch(string[] args, AtriumLog log)
    {
        Console.Error.WriteLine(UsageText);
        return (int)AtriumExitCode.Usage;
    }
}

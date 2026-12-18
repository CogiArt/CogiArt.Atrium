// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

namespace Atrium.Tool;

/// <summary>
/// Entry point of the atrium provisioning tool; without a known command it prints the usage text and returns the usage exit code.
/// </summary>
/// <param name="args">Command-line arguments of the tool.</param>
public static class Program
{
    private const int UsageExitCode = 2;
    private const string UsageText = "Usage: atrium <command> [options]";

    public static int Main(string[] args)
    {
        Console.Error.WriteLine(UsageText);
        return UsageExitCode;
    }
}

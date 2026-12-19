// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.CommandLine;

namespace Atrium.Tool.Cli;

/// <summary>
/// The <c>rotate-recovery-key</c> command line: creates the recovery key, or replaces it and re-wraps the existing backups. Interactive.
/// </summary>
public static class RotateRecoveryKeyCommand
{
    public const string Usage = "atrium rotate-recovery-key";

    /// <param name="run">Runs the command and returns the exit code.</param>
    public static Command Create(Func<int> run)
    {
        var command = new Command("rotate-recovery-key", "Create the recovery key (or replace it) and re-wrap the existing backups. Interactive.");
        command.SetAction(_ => run());
        return command;
    }
}

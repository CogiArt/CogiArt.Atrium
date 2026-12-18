// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Constants;

namespace Atrium.Tool.Cli;

/// <summary>
/// Failure of an atrium command that ends the process with the given exit code; the message is English and never holds a secret.
/// </summary>
/// <param name="code">Exit code the process returns.</param>
/// <param name="message">English text shown to the operator.</param>
public sealed class AtriumToolException(AtriumExitCode code, string message) : Exception(message)
{
    public AtriumExitCode Code { get; } = code;
}

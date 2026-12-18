// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Microsoft.Extensions.Logging;

namespace Atrium.Tool.Logging;

/// <summary>
/// Logger provider of the atrium tool: every logger it creates redacts secrets and writes to the same sinks.
/// </summary>
/// <param name="redactor">Shared redactor holding all registered secrets.</param>
/// <param name="sinks">Targets of all entries: the dated log file on Windows, standard error for the journal on Linux and Docker.</param>
/// <param name="timeProvider">Source of the local entry time.</param>
/// <param name="minimumLevel">Lowest level that is written; information by default.</param>
public sealed class AtriumLog(
    SecretRedactor redactor,
    IReadOnlyList<ILogSink> sinks,
    TimeProvider timeProvider,
    LogLevel minimumLevel = LogLevel.Information) : ILoggerProvider
{
    public SecretRedactor Redactor => redactor;

    public ILogger CreateLogger(string categoryName) => new AtriumLogger(categoryName, redactor, sinks, timeProvider, minimumLevel);

    public void Dispose()
    {
    }
}

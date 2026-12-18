// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Microsoft.Extensions.Logging;

namespace Atrium.Tool.Logging;

/// <summary>
/// Logger that formats an entry, appends exception details, redacts secrets and hands the result to every sink; a sink that fails
/// with an I/O, access or disposed-writer error is skipped so logging never breaks the command or the other sinks.
/// </summary>
/// <param name="category">Category written with each entry.</param>
/// <param name="redactor">Shared redactor holding all registered secrets.</param>
/// <param name="sinks">Targets of the redacted entries.</param>
/// <param name="timeProvider">Source of the local entry time.</param>
/// <param name="minimumLevel">Lowest level that is written.</param>
public sealed class AtriumLogger(
    string category,
    SecretRedactor redactor,
    IReadOnlyList<ILogSink> sinks,
    TimeProvider timeProvider,
    LogLevel minimumLevel) : ILogger
{
    public IDisposable? BeginScope<TState>(TState state)
        where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => logLevel != LogLevel.None && logLevel >= minimumLevel;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
    {
        if (!IsEnabled(logLevel))
        {
            return;
        }

        var text = formatter(state, exception);
        if (exception is not null)
        {
            text = text + Environment.NewLine + exception;
        }

        var record = new LogRecord(timeProvider.GetLocalNow(), logLevel, category, redactor.Redact(text));
        foreach (var sink in sinks)
        {
            try
            {
                sink.Write(record);
            }
            catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or ObjectDisposedException)
            {
            }
        }
    }
}

// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Microsoft.Extensions.Logging;

namespace Atrium.Tool.Logging;

/// <summary>
/// Logger factory over one <see cref="AtriumLog"/>, so typed loggers (ILogger&lt;T&gt;) go through the same redactor and sinks.
/// </summary>
/// <param name="log">Provider of every logger.</param>
public sealed class AtriumLoggerFactory(AtriumLog log) : ILoggerFactory
{
    public ILogger CreateLogger(string categoryName) => log.CreateLogger(categoryName);

    public void AddProvider(ILoggerProvider provider) =>
        throw new NotSupportedException("The Atrium log has a fixed set of sinks.");

    public void Dispose()
    {
    }
}

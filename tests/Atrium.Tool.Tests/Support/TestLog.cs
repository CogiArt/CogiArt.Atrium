// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Logging;
using Atrium.Tool.Tests.Logging;
using Microsoft.Extensions.Logging;

namespace Atrium.Tool.Tests.Support;

/// <summary>
/// Redacting logger factory of the tool with an in-memory sink, so tests can assert on what would have been logged.
/// </summary>
public sealed class TestLog : IDisposable
{
    private readonly LoggerFactory _factory;

    public TestLog()
    {
        _factory = new LoggerFactory([new AtriumLog(Redactor, [Sink], TimeProvider.System, LogLevel.Debug)]);
    }

    public SecretRedactor Redactor { get; } = new();

    public InMemoryLogSink Sink { get; } = new();

    public ILoggerFactory Factory => _factory;

    public ILogger<T> For<T>() => _factory.CreateLogger<T>();

    public void Dispose() => _factory.Dispose();
}

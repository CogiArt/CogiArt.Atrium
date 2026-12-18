// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Collections.Concurrent;
using Atrium.Tool.Logging;

namespace Atrium.Tool.Tests.Logging;

/// <summary>
/// Log sink that keeps every record in memory so tests can assert what would have reached a file or the journal.
/// </summary>
public sealed class InMemoryLogSink : ILogSink
{
    private readonly ConcurrentQueue<LogRecord> _records = new();

    public IReadOnlyList<LogRecord> Records => _records.ToList();

    public string AllText => string.Join('\n', _records.Select(record => record.Message));

    public void Write(LogRecord record) => _records.Enqueue(record);
}

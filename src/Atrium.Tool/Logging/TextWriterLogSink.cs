// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

namespace Atrium.Tool.Logging;

/// <summary>
/// Writes each entry as one line to a text writer, standard error in the tool, so systemd and Docker collect it in the journal or
/// the container log while standard output stays free for command results.
/// </summary>
/// <param name="writer">Target writer; not owned, never disposed here.</param>
public sealed class TextWriterLogSink(TextWriter writer) : ILogSink
{
    private readonly Lock _gate = new();

    public void Write(LogRecord record)
    {
        lock (_gate)
        {
            writer.WriteLine(record.ToLine());
            writer.Flush();
        }
    }
}

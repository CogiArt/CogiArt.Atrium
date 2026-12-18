// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Logging;

namespace Atrium.Tool.Tests.Logging;

/// <summary>
/// Log sink that fails like a full disk on every write.
/// </summary>
public sealed class ThrowingLogSink : ILogSink
{
    public void Write(LogRecord record) => throw new IOException("There is not enough space on the disk.");
}

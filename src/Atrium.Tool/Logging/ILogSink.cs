// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

namespace Atrium.Tool.Logging;

public interface ILogSink
{
    void Write(LogRecord record);
}

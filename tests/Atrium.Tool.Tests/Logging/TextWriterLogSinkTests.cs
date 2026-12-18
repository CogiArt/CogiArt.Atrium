// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Logging;
using Microsoft.Extensions.Logging;
using Shouldly;

namespace Atrium.Tool.Tests.Logging;

[TestFixture]
public class TextWriterLogSinkTests
{
    private const string Secret = "Zm9vYmFyLXNlY3JldC12YWx1ZS0zMi1ieXRlcy14eXo";

    [Test]
    public void Text_writer_sink_writes_redacted_line_for_the_journal()
    {
        using var writer = new StringWriter();
        var redactor = new SecretRedactor();
        redactor.Register(Secret);
        using (var log = new AtriumLog(redactor, [new TextWriterLogSink(writer)], TimeProvider.System))
        {
            log.CreateLogger("Test").LogError("failed {Value}", Secret);
        }

        writer.ToString().ShouldContain("Error Test: failed " + SecretRedactor.Mask);
        writer.ToString().ShouldNotContain(Secret);
    }
}

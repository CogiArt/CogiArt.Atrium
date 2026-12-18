// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Logging;
using Microsoft.Extensions.Logging;
using Shouldly;

namespace Atrium.Tool.Tests.Logging;

[TestFixture]
public class AtriumLogTests
{
    private const string Secret = "Zm9vYmFyLXNlY3JldC12YWx1ZS0zMi1ieXRlcy14eXo";
    private static readonly DateTimeOffset Now = new(2026, 12, 18, 23, 30, 0, TimeSpan.Zero);

    private SecretRedactor _redactor = null!;
    private InMemoryLogSink _sink = null!;
    private AtriumLog _log = null!;

    [SetUp]
    public void SetUp()
    {
        _redactor = new SecretRedactor();
        _sink = new InMemoryLogSink();
        _log = new AtriumLog(_redactor, [_sink], new FixedTimeProvider(Now, TimeZoneInfo.Utc));
    }

    [TearDown]
    public void TearDown() => _log.Dispose();

    [Test]
    public void Registered_secret_never_reaches_sink()
    {
        _redactor.Register(Secret);
        var logger = _log.CreateLogger("Test");

        logger.LogInformation("Generated admin password {Value}", Secret);
        logger.LogError(new InvalidOperationException("outer", new IOException("initdb failed with " + Secret)), "Cluster init failed");

        _sink.Records.Count.ShouldBe(2);
        _sink.AllText.ShouldNotContain(Secret);
        _sink.AllText.ShouldContain(SecretRedactor.Mask);
        _sink.AllText.ShouldContain("initdb failed with");
    }

    [Test]
    public void Secret_split_over_format_args_is_redacted()
    {
        _redactor.Register(Secret);
        var logger = _log.CreateLogger("Test");

        logger.LogWarning("{First}{Second}", Secret[..10], Secret[10..]);

        _sink.AllText.ShouldBe(SecretRedactor.Mask);
    }

    [Test]
    public void Entries_below_minimum_level_are_dropped()
    {
        var logger = _log.CreateLogger("Test");

        logger.LogDebug("noise");
        logger.LogInformation("kept");

        _sink.Records.Select(record => record.Message).ShouldBe(["kept"]);
    }

    [Test]
    public void Typed_logger_from_a_logger_factory_writes_with_the_type_as_category()
    {
        using var factory = LoggerFactory.Create(builder => builder.AddProvider(_log));
        var logger = factory.CreateLogger<AtriumLogTests>();

        logger.LogInformation("hello");

        _sink.Records.Single().Category.ShouldBe(typeof(AtriumLogTests).FullName);
    }

    [Test]
    public void Failing_sink_does_not_stop_the_other_sinks_or_the_caller()
    {
        var failing = new ThrowingLogSink();
        using var log = new AtriumLog(_redactor, [failing, _sink], new FixedTimeProvider(Now, TimeZoneInfo.Utc));

        Should.NotThrow(() => log.CreateLogger("Test").LogError("disk full"));

        _sink.Records.Single().Message.ShouldBe("disk full");
    }

    [Test]
    public void Line_break_in_a_message_cannot_forge_a_new_entry()
    {
        _log.CreateLogger("Test").LogInformation("name {Value}", "x\n2026-12-18T23:30:00.000+00:00 Error Forged: injected");

        var lines = _sink.Records.Single().ToLine().Split('\n');
        lines.Length.ShouldBe(2);
        lines[1].ShouldStartWith(" ");
    }

    [TestCase("\u2028")]
    [TestCase("\u2029")]
    [TestCase("\u0085")]
    [TestCase("\v")]
    [TestCase("\f")]
    public void Unicode_and_vertical_line_breaks_cannot_forge_a_new_entry(string lineBreak)
    {
        _log.CreateLogger("Test").LogInformation("name {Value}", "x" + lineBreak + "2026-12-18 Error Forged: injected");

        var line = _sink.Records.Single().ToLine();
        line.ShouldNotContain(lineBreak);
        line.Split('\n').Length.ShouldBe(2);
        line.Split('\n')[1].ShouldStartWith(" ");
    }

    [Test]
    public void Escape_sequences_are_not_written_to_the_terminal_or_journal()
    {
        _log.CreateLogger("Test").LogInformation("name {Value}", "\u001b[31mred\u001b[0m");

        _sink.Records.Single().ToLine().ShouldNotContain("\u001b");
    }

    [Test]
    public void Disposed_writer_does_not_break_the_caller()
    {
        var writer = new StringWriter();
        writer.Dispose();
        using var log = new AtriumLog(_redactor, [new TextWriterLogSink(writer), _sink], new FixedTimeProvider(Now, TimeZoneInfo.Utc));

        Should.NotThrow(() => log.CreateLogger("Test").LogError("after dispose"));

        _sink.Records.Single().Message.ShouldBe("after dispose");
    }
}

// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Logging;
using Microsoft.Extensions.Logging;
using Shouldly;

namespace Atrium.Tool.Tests.Logging;

[TestFixture]
public class FileLogSinkTests
{
    private const string Secret = "Zm9vYmFyLXNlY3JldC12YWx1ZS0zMi1ieXRlcy14eXo";
    private static readonly TimeZoneInfo PlusOne =
        TimeZoneInfo.CreateCustomTimeZone("Test+1", TimeSpan.FromHours(1), "Test+1", "Test+1");
    private static readonly DateTimeOffset JustAfterLocalMidnight = new(2026, 12, 19, 0, 30, 0, TimeSpan.FromHours(1));

    private string _directory = null!;

    [SetUp]
    public void SetUp() => _directory = Directory.CreateTempSubdirectory().FullName;

    [TearDown]
    public void TearDown() => Directory.Delete(_directory, true);

    [Test]
    public void Log_file_name_uses_iso_date()
    {
        FileLogSink.FileNameFor(new DateTimeOffset(2026, 12, 18, 23, 30, 0, TimeSpan.Zero)).ShouldBe("atrium-2026-12-18.log");
    }

    [Test]
    public void File_is_chosen_by_the_local_date_not_the_utc_date()
    {
        WriteEntries(new SecretRedactor(), "first");

        File.Exists(Path.Combine(_directory, "atrium-2026-12-19.log")).ShouldBeTrue();
        File.Exists(Path.Combine(_directory, "atrium-2026-12-18.log")).ShouldBeFalse();
    }

    [Test]
    public void Entries_are_appended_and_redacted()
    {
        var redactor = new SecretRedactor();
        redactor.Register(Secret);

        WriteEntries(redactor, "first " + Secret, "second");

        var text = File.ReadAllText(Path.Combine(_directory, "atrium-2026-12-19.log"));
        text.ShouldContain("first " + SecretRedactor.Mask);
        text.ShouldContain("second");
        text.ShouldNotContain(Secret);
    }

    [Test]
    public void Log_file_that_is_a_symbolic_link_is_not_written_through()
    {
        var target = Path.Combine(_directory, "elsewhere.txt");
        File.WriteAllText(target, string.Empty);
        try
        {
            File.CreateSymbolicLink(Path.Combine(_directory, "atrium-2026-12-19.log"), target);
        }
        catch (Exception failure) when (failure is UnauthorizedAccessException or IOException)
        {
            Assert.Ignore("This account may not create symbolic links.");
        }

        Should.Throw<IOException>(() => new FileLogSink(_directory).Write(
            new LogRecord(JustAfterLocalMidnight, LogLevel.Information, "Test", "redirected?")));

        File.ReadAllText(target).ShouldBeEmpty();
    }

    [Test]
    [Platform("Win")]
    public void Log_folder_that_is_a_junction_is_not_written_through()
    {
        var target = Directory.CreateDirectory(Path.Combine(_directory, "target")).FullName;
        var junction = Path.Combine(_directory, "logs");
        using (var process = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("cmd.exe", $"/c mklink /J \"{junction}\" \"{target}\"")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
        })!)
        {
            process.WaitForExit();
        }

        try
        {
            Should.Throw<IOException>(() => new FileLogSink(junction).Write(
                new LogRecord(JustAfterLocalMidnight, LogLevel.Information, "Test", "redirected?")));

            Directory.EnumerateFiles(target).ShouldBeEmpty();
        }
        finally
        {
            Directory.Delete(junction);
        }
    }

    private void WriteEntries(SecretRedactor redactor, params string[] messages)
    {
        using var log = new AtriumLog(redactor, [new FileLogSink(_directory)], new FixedTimeProvider(JustAfterLocalMidnight, PlusOne));
        var logger = log.CreateLogger("Test");
        foreach (var message in messages)
        {
            logger.LogInformation("{Message}", message);
        }
    }
}

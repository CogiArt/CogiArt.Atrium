// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Postgres;
using Shouldly;

namespace Atrium.Tool.Tests.Postgres;

[TestFixture]
public class PgHbaWriterTests
{
    private static readonly HbaEntry[] Entries =
    [
        new("postgres", "atrium_admin"),
        new("pennino", "pennino"),
        new("pennino", "atrium_backup"),
    ];

    [Test]
    public void Hba_contains_no_all_lines()
    {
        var lines = RuleLines(PgHbaWriter.Render(Entries));

        lines.ShouldNotBeEmpty();
        lines.ShouldAllBe(line => !line.Split(' ', StringSplitOptions.RemoveEmptyEntries).Contains("all"));
    }

    [Test]
    public void Hba_lines_are_loopback_scram_only()
    {
        RuleLines(PgHbaWriter.Render(Entries)).ShouldBe(
        [
            "host postgres atrium_admin 127.0.0.1/32 scram-sha-256",
            "host pennino pennino 127.0.0.1/32 scram-sha-256",
            "host pennino atrium_backup 127.0.0.1/32 scram-sha-256",
        ]);
    }

    [Test]
    public void Repeated_entry_is_written_once()
    {
        RuleLines(PgHbaWriter.Render([new("postgres", "atrium_admin"), new("postgres", "atrium_admin")])).Count.ShouldBe(1);
    }

    [TestCase("all", "pennino")]
    [TestCase("pennino", "all")]
    [TestCase("sameuser", "pennino")]
    [TestCase("samerole", "pennino")]
    [TestCase("replication", "pennino")]
    [TestCase("pennino", "+group")]
    [TestCase("@file", "pennino")]
    [TestCase("a b", "pennino")]
    [TestCase("pennino\nhost", "pennino")]
    [TestCase("Pennino", "pennino")]
    [TestCase("", "pennino")]
    public void Keywords_and_unsafe_names_are_refused(string database, string role)
    {
        Should.Throw<ArgumentException>(() => new HbaEntry(database, role));
    }

    private static List<string> RuleLines(string text) =>
        text.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(line => !line.StartsWith('#'))
            .ToList();
}

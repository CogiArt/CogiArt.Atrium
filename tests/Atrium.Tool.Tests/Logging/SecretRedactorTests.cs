// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Logging;
using Shouldly;

namespace Atrium.Tool.Tests.Logging;

[TestFixture]
public class SecretRedactorTests
{
    private const string Secret = "Zm9vYmFyLXNlY3JldC12YWx1ZS0zMi1ieXRlcy14eXo";

    private SecretRedactor _redactor = null!;

    [SetUp]
    public void SetUp() => _redactor = new SecretRedactor();

    [Test]
    public void Registered_secret_is_masked()
    {
        _redactor.Register(Secret);

        _redactor.Redact("key " + Secret + " end").ShouldBe("key " + SecretRedactor.Mask + " end");
    }

    [Test]
    public void Longer_secret_is_replaced_before_a_shorter_one_it_contains()
    {
        _redactor.Register(Secret[..12]);
        _redactor.Register(Secret);

        _redactor.Redact("key " + Secret).ShouldBe("key " + SecretRedactor.Mask);
    }

    [Test]
    public void Secret_read_with_trailing_line_break_is_masked_without_it()
    {
        _redactor.Register(Secret + "\r\n");

        _redactor.Redact("key " + Secret).ShouldBe("key " + SecretRedactor.Mask);
    }

    [TestCase("")]
    [TestCase("   ")]
    public void Empty_secret_is_refused(string secret)
    {
        Should.Throw<ArgumentException>(() => _redactor.Register(secret));
    }

    [TestCase("Host=127.0.0.1;Password=hunter2;Database=pennino")]
    [TestCase("Host=127.0.0.1;SSL Password=hunter2;Database=pennino")]
    [TestCase("PGPASSWORD=hunter2 pg_dump --dbname=pennino")]
    [TestCase("Host=127.0.0.1;Password = 'hunter2';Database=pennino")]
    [TestCase("{\"password\":\"hunter2\",\"database\":\"pennino\"}")]
    [TestCase("app_password: hunter2")]
    [TestCase("postgres://pennino:hunter2@127.0.0.1:5580/pennino")]
    public void Password_in_free_text_is_masked_even_when_not_registered(string text)
    {
        var redacted = _redactor.Redact(text);

        redacted.ShouldNotContain("hunter2");
        redacted.ShouldContain(SecretRedactor.Mask);
    }
}

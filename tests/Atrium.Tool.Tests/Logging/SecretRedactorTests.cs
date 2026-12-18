// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Logging;
using Shouldly;

namespace Atrium.Tool.Tests.Logging;

[TestFixture]
public class SecretRedactorTests
{
    private const string Secret = "Zm9vYmFyLXNlY3JldC12YWx1ZS0zMi1ieXRlcy14eXo";
    private const int LongRunLength = 40_000;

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
    [TestCase("{'password': 'hunter2', 'database': 'pennino'}")]
    [TestCase("{\"body\":\"{\\\"Password\\\":\\\"hunter2\\\"}\"}")]
    public void Password_in_free_text_is_masked_even_when_not_registered(string text)
    {
        var redacted = _redactor.Redact(text);

        redacted.ShouldNotContain("hunter2");
        redacted.ShouldContain(SecretRedactor.Mask);
    }

    [TestCase("p/ss")]
    [TestCase("p@ss")]
    [TestCase("p:ss")]
    [TestCase("p%40ss")]
    [TestCase("p@ss/w:rd")]
    public void Uri_password_is_masked_up_to_the_last_at_before_the_host(string password)
    {
        _redactor.Redact("postgres://pennino:" + password + "@127.0.0.1:5580/pennino")
            .ShouldBe("postgres://pennino:" + SecretRedactor.Mask + "@127.0.0.1:5580/pennino");
    }

    [TestCase("\"a.b\"")]
    [TestCase("\"a:b\"")]
    [TestCase("\"a(b)c\"")]
    [TestCase("\"a'b\"")]
    [TestCase("\"a*b\"")]
    [TestCase("\"a;b\"")]
    [TestCase("\"a]b\"")]
    [TestCase("\"a\\\"b;c\"")]
    [TestCase("\"a\"\"b;c\"")]
    [TestCase("'a;b'")]
    [TestCase("'a''b;c'")]
    [TestCase("'a\"b;c'")]
    [TestCase("abc")]
    public void Password_value_is_masked_completely_and_the_rest_kept(string value)
    {
        _redactor.Redact("Host=h;Password=" + value + ";Database=pennino")
            .ShouldBe("Host=h;Password=" + SecretRedactor.Mask + ";Database=pennino");
    }

    [Test]
    public void Long_runs_without_a_password_are_redacted_in_linear_time()
    {
        var text = new string('A', LongRunLength) + " " + new string('a', LongRunLength) + " Password=hunter2";
        var watch = System.Diagnostics.Stopwatch.StartNew();

        var redacted = _redactor.Redact(text);

        watch.Elapsed.ShouldBeLessThan(TimeSpan.FromSeconds(1));
        redacted.ShouldNotContain("hunter2");
    }
}

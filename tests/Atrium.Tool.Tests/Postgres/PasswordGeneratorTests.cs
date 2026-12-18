// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Logging;
using Atrium.Tool.Postgres;
using Shouldly;

namespace Atrium.Tool.Tests.Postgres;

[TestFixture]
public class PasswordGeneratorTests
{
    [Test]
    public void Password_has_32_random_bytes_base64url()
    {
        var password = PasswordGenerator.New(new SecretRedactor());

        password.Length.ShouldBe(43);
        password.ShouldMatch("^[A-Za-z0-9_-]{43}$");
        Convert.FromBase64String(password.Replace('-', '+').Replace('_', '/') + "=").Length.ShouldBe(32);
    }

    [Test]
    public void Two_passwords_differ()
    {
        var redactor = new SecretRedactor();

        PasswordGenerator.New(redactor).ShouldNotBe(PasswordGenerator.New(redactor));
    }

    [Test]
    public void Password_is_registered_with_the_redactor()
    {
        var redactor = new SecretRedactor();

        var password = PasswordGenerator.New(redactor);

        redactor.Redact("value " + password).ShouldBe("value " + SecretRedactor.Mask);
    }
}

// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Logging;
using Shouldly;

namespace Atrium.Tool.Tests.Logging;

[TestFixture]
public class ConnectionStringRedactorTests
{
    [TestCase("Host=127.0.0.1;Port=5580;Username=dictor;Password=s3cret;Database=dictor")]
    [TestCase("Host=127.0.0.1;Port=5580;Username=dictor;PWD=s3cret;Database=dictor")]
    [TestCase("Host=127.0.0.1;Port=5580;Username=dictor;password=\"s3;cret\";Database=dictor")]
    [TestCase("Host=127.0.0.1;Port=5580;Username=dictor;SSL Password=s3cret;Database=dictor")]
    [TestCase("Host=127.0.0.1;Port=5580;Username=dictor;SslPassword=s3cret;Database=dictor")]
    public void Connection_string_password_removed(string connectionString)
    {
        var redacted = ConnectionStringRedactor.Redact(connectionString);

        redacted.ShouldNotContain("s3");
        redacted.ShouldNotContain("cret");
        redacted.ShouldContain("dictor");
        redacted.ShouldContain("5580");
    }

    [Test]
    public void Malformed_connection_string_is_masked_completely()
    {
        ConnectionStringRedactor.Redact("Host=127.0.0.1;Password=\"unterminated s3cret").ShouldBe(SecretRedactor.Mask);
    }
}

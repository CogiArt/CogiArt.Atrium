// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Logging;
using Shouldly;

namespace Atrium.Tool.Tests.Logging;

[TestFixture]
public class ConnectionStringRedactorTests
{
    [TestCase("Host=127.0.0.1;Port=5580;Username=pennino;Password=s3cret;Database=pennino")]
    [TestCase("Host=127.0.0.1;Port=5580;Username=pennino;PWD=s3cret;Database=pennino")]
    [TestCase("Host=127.0.0.1;Port=5580;Username=pennino;password=\"s3;cret\";Database=pennino")]
    [TestCase("Host=127.0.0.1;Port=5580;Username=pennino;SSL Password=s3cret;Database=pennino")]
    [TestCase("Host=127.0.0.1;Port=5580;Username=pennino;SslPassword=s3cret;Database=pennino")]
    public void Connection_string_password_removed(string connectionString)
    {
        var redacted = ConnectionStringRedactor.Redact(connectionString);

        redacted.ShouldNotContain("s3");
        redacted.ShouldNotContain("cret");
        redacted.ShouldContain("pennino");
        redacted.ShouldContain("5580");
    }

    [Test]
    public void Malformed_connection_string_is_masked_completely()
    {
        ConnectionStringRedactor.Redact("Host=127.0.0.1;Password=\"unterminated s3cret").ShouldBe(SecretRedactor.Mask);
    }
}

// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Apps;
using Atrium.Tool.Logging;
using Npgsql;
using Shouldly;

namespace Atrium.Tool.Tests.Apps;

[TestFixture]
public class AppSecretsTests
{
    private static readonly byte[] Key = Enumerable.Range(0, 32).Select(value => (byte)value).ToArray();

    [Test]
    public void Connection_string_contains_port_from_registry()
    {
        var values = AppSecrets.BuildAndRegister(5583, new AppCredentials("pennino", DatabaseName.Parse("pennino"), "p;w'd=x"), Key, @"C:\ProgramData\Atrium\atrium.json", new SecretRedactor());

        var connection = new NpgsqlConnectionStringBuilder(values[SecretNames.ConnectionString]);
        connection.Host.ShouldBe("127.0.0.1");
        connection.Port.ShouldBe(5583);
        connection.Database.ShouldBe("pennino");
        connection.Username.ShouldBe("pennino");
        connection.Password.ShouldBe("p;w'd=x");
    }

    [Test]
    public void Kept_password_leaves_the_connection_string_out_and_speech_values_wait_for_p3()
    {
        var values = AppSecrets.BuildAndRegister(5583, new AppCredentials("pennino", DatabaseName.Parse("pennino"), null), Key, @"C:\ProgramData\Atrium\atrium.json", new SecretRedactor());

        values.Keys.Order().ShouldBe([SecretNames.BackupKey, SecretNames.RegistryPath]);
        values[SecretNames.RegistryPath].ShouldBe(@"C:\ProgramData\Atrium\atrium.json");
    }

    [Test]
    public void Backup_key_is_base64_and_redacted()
    {
        var redactor = new SecretRedactor();

        var values = AppSecrets.BuildAndRegister(5583, new AppCredentials("pennino", DatabaseName.Parse("pennino"), null), Key, @"C:\x\atrium.json", redactor);

        Convert.FromBase64String(values[SecretNames.BackupKey]).ShouldBe(Key);
        redactor.Redact("key " + values[SecretNames.BackupKey]).ShouldNotContain(values[SecretNames.BackupKey]);
    }

    [Test]
    public void Connection_string_as_written_is_redacted()
    {
        var redactor = new SecretRedactor();

        var values = AppSecrets.BuildAndRegister(5583, new AppCredentials("pennino", DatabaseName.Parse("pennino"), "p;w'd=x"), Key, @"C:\x\atrium.json", redactor);

        redactor.Redact("failed: " + values[SecretNames.ConnectionString]).ShouldNotContain("p;w'd=x");
        redactor.Redact("failed: " + values[SecretNames.ConnectionString]).ShouldNotContain(values[SecretNames.ConnectionString]);
    }
}

// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Constants;
using Atrium.Tool.Logging;
using Npgsql;

namespace Atrium.Tool.Apps;

/// <summary>
/// The values written into an app's secrets: the connection string over 127.0.0.1 only when a new password was set (a kept password
/// leaves the existing file as it is), the app's backup key as standard Base64 of its 32 bytes, and the path of the registry. The
/// speech values are added in P3; an empty file would override the app's own default, so they are left out until then.
/// </summary>
public static class AppSecrets
{
    /// <param name="port">PostgreSQL port recorded in the registry.</param>
    /// <param name="credentials">Role, database and, if one was set, the new password.</param>
    /// <param name="backupKey">The app key from the escrow.</param>
    /// <param name="registryPath">Full path of atrium.json.</param>
    /// <param name="redactor">Receives the backup key and the connection string before either can reach a log.</param>
    public static IReadOnlyDictionary<string, string> BuildAndRegister(int port, AppCredentials credentials, byte[] backupKey, string registryPath, SecretRedactor redactor)
    {
        var key = Convert.ToBase64String(backupKey);
        var values = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            [SecretNames.BackupKey] = key,
            [SecretNames.RegistryPath] = registryPath,
        };
        if (credentials.NewPassword is { } password)
        {
            values[SecretNames.ConnectionString] = new NpgsqlConnectionStringBuilder
            {
                Host = AtriumDefaults.LoopbackAddress,
                Port = port,
                Database = credentials.Database.Value,
                Username = credentials.Role,
                Password = password,
            }.ConnectionString;
        }

        redactor.Register(key);
        if (values.TryGetValue(SecretNames.ConnectionString, out var connectionString))
        {
            redactor.Register(connectionString);
        }

        return values;
    }
}

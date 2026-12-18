// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Data.Common;

namespace Atrium.Tool.Logging;

/// <summary>
/// Removes every password-like key (Password, Pwd, Psw, SSL Password and similar) from a connection string before it is logged;
/// a string that cannot be parsed is masked completely.
/// </summary>
public static class ConnectionStringRedactor
{
    private static readonly string[] PasswordKeyParts = ["password", "pwd", "psw"];

    public static string Redact(string connectionString)
    {
        try
        {
            var builder = new DbConnectionStringBuilder { ConnectionString = connectionString };
            foreach (var key in builder.Keys.Cast<string>().Where(IsPasswordKey).ToList())
            {
                builder.Remove(key);
            }

            return builder.ConnectionString;
        }
        catch (ArgumentException)
        {
            return SecretRedactor.Mask;
        }
    }

    private static bool IsPasswordKey(string key) =>
        PasswordKeyParts.Any(part => key.Contains(part, StringComparison.OrdinalIgnoreCase));
}

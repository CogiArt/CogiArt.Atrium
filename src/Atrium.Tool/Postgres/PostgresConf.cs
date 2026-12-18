// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Globalization;
using System.Text;
using Atrium.Tool.Constants;

namespace Atrium.Tool.Postgres;

/// <summary>
/// Appends Atrium's settings to postgresql.conf after initdb (later lines win in PostgreSQL): loopback only, the recorded port,
/// SCRAM password hashing and a log folder inside the cluster for diagnosis.
/// </summary>
public static class PostgresConf
{
    public const string FileName = "postgresql.conf";

    private const string Header = "# Atrium (written by atrium ensure)";
    private static readonly Encoding Ascii = Encoding.ASCII;

    public static void AppendAtriumSettings(string dataDir, int port)
    {
        var lines = new[]
        {
            string.Empty,
            Header,
            $"listen_addresses = '{AtriumDefaults.LoopbackAddress}'",
            string.Create(CultureInfo.InvariantCulture, $"port = {port}"),
            "password_encryption = scram-sha-256",
            "logging_collector = on",
            "log_directory = 'log'",
        };
        File.AppendAllLines(Path.Combine(dataDir, FileName), lines, Ascii);
    }
}

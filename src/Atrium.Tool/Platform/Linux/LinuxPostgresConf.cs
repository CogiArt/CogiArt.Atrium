// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Globalization;
using System.Text;
using Atrium.Tool.Constants;

namespace Atrium.Tool.Platform.Linux;

/// <summary>
/// The settings Atrium appends to the <c>postgresql.conf</c> of its own cluster on Linux: loopback only, the cluster's own port and
/// socket folder, so the distribution's <c>main</c> cluster (port 5432, <c>/var/run/postgresql</c>) is never touched or confused.
/// </summary>
public static class LinuxPostgresConf
{
    public const string SocketFolder = "/var/run/postgresql";
    private const string Header = "# Atrium (written by atrium ensure)";

    public static string Render(int port) =>
        new StringBuilder()
            .Append('\n').Append(Header).Append('\n')
            .Append(string.Create(CultureInfo.InvariantCulture, $"listen_addresses = '{AtriumDefaults.LoopbackAddress}'\n"))
            .Append(string.Create(CultureInfo.InvariantCulture, $"port = {port}\n"))
            .Append(string.Create(CultureInfo.InvariantCulture, $"unix_socket_directories = '{SocketFolder}'\n"))
            .Append("password_encryption = scram-sha-256\n")
            .Append("logging_collector = off\n")
            .ToString();
}

// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Constants;

namespace Atrium.Tool.Backup;

/// <summary>
/// How the backup reaches the cluster: Windows connects to loopback TCP with the backup role's password; Linux connects to the local
/// socket as that role by peer authentication and has no password.
/// </summary>
/// <param name="Host">Host name or socket folder.</param>
/// <param name="DumpExecutable">File name of pg_dump.</param>
/// <param name="UsesPassword">True when the role has a password in the admin folder.</param>
public sealed record PgConnectionStyle(string Host, string DumpExecutable, bool UsesPassword)
{
    public static PgConnectionStyle Windows { get; } = new(AtriumDefaults.LoopbackAddress, "pg_dump.exe", true);

    public static PgConnectionStyle Linux { get; } = new(Platform.Linux.LinuxPostgresConf.SocketFolder, "pg_dump", false);
}

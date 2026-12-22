// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

namespace Atrium.Tool.Platform.Docker;

/// <summary>
/// Names and paths of the Docker flavour: the image sets <see cref="ModeVariable"/>, the compose fragment mounts the volumes and the secret.
/// </summary>
public static class DockerSettings
{
    public const string ModeVariable = "ATRIUM_DOCKER";
    public const string ModeOn = "1";
    public const string AdminPasswordFileVariable = "ATRIUM_ADMIN_PASSWORD_FILE";
    public const string PostgresHostVariable = "ATRIUM_POSTGRES_HOST";
    public const string DefaultAdminPasswordFile = "/run/secrets/atrium-admin";
    public const string DefaultPostgresHost = "atrium-postgres";
    public const string DefaultPostgresRole = "postgres";
    public const int DefaultPostgresPort = 5432;
    public const string RegistryRoot = "/atrium/registry";
    public const string AdminRoot = "/atrium/admin";
    public const string DataRoot = "/atrium/data";
    public const string PostgresDataFolder = "/var/lib/postgresql";
    public const string LockFileName = "atrium.lock";
    public const string MountInfoFile = "/proc/self/mountinfo";
    public const string ScramOnly = "ScramSHA256";
    public const string ServerVersionSql = "SHOW server_version";

    public static readonly TimeSpan HealthTimeout = TimeSpan.FromMinutes(2);
    public static readonly TimeSpan HealthInterval = TimeSpan.FromSeconds(1);

    public static bool IsActive => string.Equals(Environment.GetEnvironmentVariable(ModeVariable), ModeOn, StringComparison.Ordinal);

    public static string AdminPasswordFile => Environment.GetEnvironmentVariable(AdminPasswordFileVariable) is { Length: > 0 } path ? path : DefaultAdminPasswordFile;

    public static string PostgresHost => Environment.GetEnvironmentVariable(PostgresHostVariable) is { Length: > 0 } host ? host : DefaultPostgresHost;
}

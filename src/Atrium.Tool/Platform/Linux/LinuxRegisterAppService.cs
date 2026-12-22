// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Text;
using System.Text.RegularExpressions;
using Atrium.Tool.Apps;
using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Locking;
using Atrium.Tool.Logging;
using Atrium.Tool.Paths;
using Atrium.Tool.Postgres;
using Atrium.Tool.Processes;
using Atrium.Tool.Registry;
using Atrium.Tool.Speech;
using Microsoft.Extensions.Logging;

namespace Atrium.Tool.Platform.Linux;

/// <summary>
/// <c>atrium register-app</c> on Debian/Ubuntu: the app's own login role without a password and its own database, one peer line that
/// lets only the app's operating-system user act as that role, an environment file (<c>ConnectionStrings__Default</c> over the socket,
/// no secret in it) readable by root and the app's group only, and the registry entry. Speech clients, key rings and models follow in
/// later steps. The role and database are created only when missing; one that exists and belongs to someone else is refused.
/// </summary>
/// <param name="provisioningLock">Serialises provisioning runs.</param>
/// <param name="store">The registry.</param>
/// <param name="adminFactory">Connects to the cluster as postgres through the socket.</param>
/// <param name="provisioner">Rewrites pg_hba.conf and pg_ident.conf.</param>
/// <param name="runner">Runs id and chown.</param>
/// <param name="redactor">Learns the speech key of the app.</param>
/// <param name="time">Clock for the registration time.</param>
/// <param name="logger">Progress log.</param>
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed partial class LinuxRegisterAppService(
    IProvisioningLock provisioningLock,
    IRegistryStore store,
    AtriumLayout layout,
    Func<int, IPostgresAdmin> adminFactory,
    LinuxClusterProvisioner provisioner,
    IProcessRunner runner,
    SecretRedactor redactor,
    TimeProvider time,
    ILogger<LinuxRegisterAppService> logger)
{
    private const string DefaultAppVersion = AtriumDefaults.UnknownVersion;
    private const string EnvironmentKey = "ConnectionStrings__Default";
    private const string ReloadSql = "SELECT pg_catalog.pg_reload_conf()";
    private const UnixFileMode EnvironmentMode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead;
    private const UnixFileMode BackupFolderMode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute | UnixFileMode.GroupRead | UnixFileMode.GroupExecute;
    private const UnixFileMode AppMadeFolderMode = BackupFolderMode | UnixFileMode.GroupWrite;
    private static readonly string[] ReservedUsers = ["root", "postgres"];
    private static readonly TimeSpan CommandTimeout = TimeSpan.FromMinutes(1);

    public Task RunAsync(AppId app, string osUser, string serviceName, string environmentFile, CancellationToken cancellationToken) =>
        RunAsync(app, osUser, serviceName, environmentFile, keyringDir: null, cancellationToken);

    public async Task RunAsync(AppId app, string osUser, string serviceName, string environmentFile, string? keyringDir, CancellationToken cancellationToken)
        => await RunAsync(new LinuxRegisterAppRequest(app, osUser, serviceName, environmentFile, keyringDir), cancellationToken).ConfigureAwait(false);

    public async Task RunAsync(LinuxRegisterAppRequest request, CancellationToken cancellationToken)
    {
        var (app, osUser, serviceName, environmentFile, keyringDir, appVersion, atriumMinVersion, _) = request;
        if (!OsUser().IsMatch(osUser) || !Path.IsPathFullyQualified(environmentFile) || serviceName.Any(char.IsControl))
        {
            throw new AtriumToolException(AtriumExitCode.Usage, "The OS user, the service name or the environment file path is not valid. Nothing was changed.");
        }

        using var held = provisioningLock.Acquire(TimeSpan.FromMinutes(AtriumDefaults.LockWaitMinutes));
        var registry = store.Read();
        if (registry is null || registry.Removed)
        {
            throw new AtriumToolException(AtriumExitCode.Error, "Atrium is not installed on this computer; run atrium ensure first. Nothing was changed.");
        }

        AtriumMinVersion.Require(atriumMinVersion, registry.AtriumVersion);
        if (ReservedUsers.Contains(osUser))
        {
            throw new AtriumToolException(AtriumExitCode.Usage, $"The OS user {osUser} cannot be an app account. Nothing was changed.");
        }

        var group = GroupOf(osUser);
        if (!string.Equals(group, osUser, StringComparison.Ordinal))
        {
            throw new AtriumToolException(AtriumExitCode.Error, $"The primary group of {osUser} is {group}; it must be a group of the same name that only this app uses. Nothing was changed.");
        }

        var database = request.Database ?? DatabaseName.From(app);
        var role = app.Value;
        var existing = registry.Apps.FirstOrDefault(entry => string.Equals(entry.Id, app.Value, StringComparison.Ordinal));
        if (existing is not null && !string.Equals(existing.Database, database.Value, StringComparison.Ordinal))
        {
            throw new AtriumToolException(AtriumExitCode.Error, $"'{app.Value}' is registered with the database '{existing.Database}'; its database cannot change. Nothing was changed.");
        }

        if (registry.Apps.Any(other => other != existing && string.Equals(other.ServiceAccount, osUser, StringComparison.Ordinal)))
        {
            throw new AtriumToolException(AtriumExitCode.Error, $"The OS user {osUser} belongs to another app; nothing was changed.");
        }

        if (keyringDir is not null)
        {
            CheckKeyringFolder(app, keyringDir, registry, environmentFile);
        }

        var admin = adminFactory(registry.Postgres.Port);
        await EnsureRoleAndDatabaseAsync(admin, role, database, cancellationToken).ConfigureAwait(false);
        var apps = registry.Apps.Where(other => other != existing).Append(Entry(app, database, role, serviceName, osUser, environmentFile, existing, keyringDir, appVersion, atriumMinVersion)).ToList();
        provisioner.WriteAccessFiles(apps.Select(entry => (entry.ServiceAccount, entry.Role, entry.Database)).ToList());
        await admin.ExecuteAsync(ReloadSql, cancellationToken).ConfigureAwait(false);
        EnsureBackupFolders(app, group);
        var speechLines = registry.Stt is { } stt ? SpeechLines(app, stt, environmentFile) : [];
        if (keyringDir is not null)
        {
            EnsureKeyringFolder(keyringDir, osUser, group);
        }

        WriteEnvironmentFile(environmentFile, group, registry.Postgres.Port, database, role, speechLines);
        store.Write(registry with { Apps = apps });
        logger.LogInformation("Registered app {App} for OS user {User}.", app.Value, osUser);
    }

    private static async Task EnsureRoleAndDatabaseAsync(IPostgresAdmin admin, string role, DatabaseName database, CancellationToken cancellationToken)
    {
        var owner = await admin.ScalarAsync(AppSqlBuilder.DatabaseOwner(database.Value), cancellationToken).ConfigureAwait(false) as string;
        if (owner is not null && !string.Equals(owner, role, StringComparison.Ordinal))
        {
            throw new AtriumToolException(AtriumExitCode.Error, $"The database {database} already exists and belongs to {owner}; nothing was changed.");
        }

        var roleExists = Convert.ToInt64(await admin.ScalarAsync(AppSqlBuilder.RoleExists(role), cancellationToken).ConfigureAwait(false), System.Globalization.CultureInfo.InvariantCulture) > 0;
        await admin.ExecuteAsync(roleExists ? AppSqlBuilder.RestrictRole(role) : AppSqlBuilder.CreateRoleWithoutPassword(role), cancellationToken).ConfigureAwait(false);
        if (owner is null)
        {
            await admin.ExecuteAsync(AppSqlBuilder.CreateDatabase(database.Value, role), cancellationToken).ConfigureAwait(false);
        }

        foreach (var sql in AppSqlBuilder.Privileges(database.Value, role, grantBackupRole: true))
        {
            await admin.ExecuteAsync(sql, cancellationToken).ConfigureAwait(false);
        }
    }

    private string GroupOf(string osUser)
    {
        try
        {
            return runner.Run("id", ["-gn", osUser], CommandTimeout).Output.Trim();
        }
        catch (AtriumToolException)
        {
            throw new AtriumToolException(AtriumExitCode.Error, $"The OS user {osUser} does not exist; create it first. Nothing was changed.");
        }
    }

    private void CheckKeyringFolder(AppId app, string keyringDir, AtriumRegistry registry, string environmentFile)
    {
        if (!Path.IsPathFullyQualified(keyringDir))
        {
            throw new AtriumToolException(AtriumExitCode.Usage, $"'{keyringDir}' is not an absolute path. Nothing was changed.");
        }

        var reserved = AppFolders.ForeignTo(app, registry.Apps, layout).Append(Path.GetDirectoryName(environmentFile)!);
        if (FolderOverlap.FirstClash(keyringDir, reserved) is { } clash)
        {
            throw new AtriumToolException(AtriumExitCode.Error, $"The key ring folder '{keyringDir}' overlaps '{clash}'. Nothing was changed.");
        }
    }

    private List<string> SpeechLines(AppId app, SttSection stt, string environmentFile)
    {
        if (!SpeechClientFile.IsValidName(app.Value))
        {
            throw new AtriumToolException(
                AtriumExitCode.Usage,
                $"The app id '{app.Value}' cannot use the speech service: it allows only a lowercase letter followed by letters or digits (no '_'). Nothing was changed.");
        }

        var clients = new SpeechClientFile(layout, new SpeechUnixAclWriter(runner));
        var current = File.Exists(environmentFile)
            ? UnlockedFile.ReadLines(environmentFile).FirstOrDefault(line => line.StartsWith(SecretNames.SpeechApiKey + "=", StringComparison.Ordinal))?[(SecretNames.SpeechApiKey.Length + 1)..]
            : null;
        var key = current is not null && clients.Matches(app.Value, current) ? current : PasswordGenerator.New(redactor);
        if (!ReferenceEquals(key, current))
        {
            clients.Set(app.Value, SpeechClientFile.Hash(key));
        }

        return [$"{SecretNames.SpeechApiKey}={key}", $"{SecretNames.SpeechLocalSttUrl}={stt.Url}"];
    }

    private void EnsureKeyringFolder(string folder, string osUser, string group)
    {
        PathGuard.EnsureNoReparsePoint(folder);
        Directory.CreateDirectory(folder);
        File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        runner.Run("chown", [osUser + ":" + group, folder], CommandTimeout);
    }

    private void EnsureBackupFolders(AppId app, string group)
    {
        var folder = layout.Backups(app);
        var appMade = Path.Combine(folder, AtriumPaths.AppMadeFolder);
        Directory.CreateDirectory(appMade);
        File.SetUnixFileMode(folder, BackupFolderMode);
        File.SetUnixFileMode(appMade, AppMadeFolderMode);
        runner.Run("chown", ["root:" + group, folder], CommandTimeout);
        runner.Run("chown", ["root:" + group, appMade], CommandTimeout);
    }

    private void WriteEnvironmentFile(string path, string group, int port, DatabaseName database, string role, IReadOnlyList<string> speechLines)
    {
        var folder = Path.GetDirectoryName(path)!;
        Directory.CreateDirectory(folder);
        PathGuard.EnsureNoReparsePoint(folder);
        var line = $"{EnvironmentKey}=Host={LinuxPostgresConf.SocketFolder};Port={port};Database={database.Value};Username={role}\n" + string.Concat(speechLines.Select(entry => entry + "\n"));
        var partial = path + AtriumNames.PartialSuffix;
        File.Delete(partial);
        using (var stream = new FileStream(partial, new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write, UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite }))
        {
            stream.Write(new UTF8Encoding(false).GetBytes(line));
        }

        File.SetUnixFileMode(partial, EnvironmentMode);
        runner.Run("chown", ["root:" + group, partial], CommandTimeout);
        File.Move(partial, path, overwrite: true);
    }

    private AppEntry Entry(AppId app, DatabaseName database, string role, string serviceName, string osUser, string environmentFile, AppEntry? existing, string? keyringDir, string? appVersion, string? atriumMinVersion) =>
        new(
            app.Value,
            existing?.Instance,
            appVersion ?? existing?.AppVersion ?? DefaultAppVersion,
            database.Value,
            role,
            serviceName,
            osUser,
            app.Value,
            existing?.Models ?? [],
            existing?.RegisteredAt ?? time.GetUtcNow(),
            atriumMinVersion ?? existing?.AtriumMinVersion ?? DefaultAppVersion,
            KeyringDir: keyringDir ?? existing?.KeyringDir,
            CredentialsDir: environmentFile);

    [GeneratedRegex(@"^[a-z_][a-z0-9_-]{0,31}\z", RegexOptions.CultureInvariant)]
    private static partial Regex OsUser();
}

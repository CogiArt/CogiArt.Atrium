// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Globalization;
using System.Text.Json.Nodes;
using Atrium.Backup.Format.Archive;
using Atrium.Backup.Format.Recovery;
using Atrium.Tool.Apps;
using Atrium.Tool.Backup;
using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Ensure;
using Atrium.Tool.Locking;
using Atrium.Tool.Logging;
using Atrium.Tool.Paths;
using Atrium.Tool.Postgres;
using Atrium.Tool.Registry;
using Atrium.Tool.Secrets;
using Microsoft.Extensions.Logging;

namespace Atrium.Tool.Restore;

/// <summary>
/// <c>atrium restore</c>: replaces the database of one registered app with the contents of a backup. Order, so that a wrong key or a bad
/// file changes nothing: (1) the backup is opened and its keys found (exit 9 for a missing, mistyped or foreign recovery key); (2) the
/// dump and counts are read with their checksums (exit 10 on a mismatch); (3) an empty database <c>&lt;db&gt;_restore</c> owned by the
/// app's role is created and the dump is loaded into it by a temporary unprivileged role that acts as the app's role; (4) every table
/// and large object count must equal the counts taken at backup time (exit 10, live database untouched); (5) connections to the live
/// database are cut and the databases are renamed, the old one staying as <c>&lt;db&gt;_prerestore_&lt;time&gt;</c>. The temporary role,
/// the extra pg_hba lines and a leftover restore database are removed in every outcome. A key ring folder or certificate file of the
/// app that is missing on this computer is put back from the backup; an existing one is never overwritten.
/// </summary>
/// <param name="layout">Folders of this installation.</param>
/// <param name="provisioningLock">Held for the whole restore (it edits pg_hba.conf and renames databases).</param>
/// <param name="backupLock">Keeps a nightly backup from dumping while the databases are renamed.</param>
/// <param name="store">The registry.</param>
/// <param name="acl">Sets the administrator-only access of the work folder and of restored files.</param>
/// <param name="opener">Opens the backup file.</param>
/// <param name="adminFactory">Superuser connection to a database of the cluster (port, password, database).</param>
/// <param name="restorer">Loads the dump.</param>
/// <param name="redactor">Learns the temporary password.</param>
/// <param name="time">Clock for the old database's name.</param>
/// <param name="logger">Progress log.</param>
/// <param name="mode">How the dump is loaded (Windows: temporary role; Linux: postgres by peer).</param>
public sealed class RestoreService(
    AtriumLayout layout,
    IProvisioningLock provisioningLock,
    IProvisioningLock backupLock,
    IRegistryStore store,
    IAclWriter acl,
    BackupOpener opener,
    Func<int, string, string, IPostgresAdmin> adminFactory,
    IDatabaseRestorer restorer,
    SecretRedactor redactor,
    TimeProvider time,
    ILogger<RestoreService> logger,
    RestoreMode? mode = null)
{
    private readonly RestoreMode _mode = mode ?? RestoreMode.Windows;

    private const string WorkFolder = "restore-work";
    private const string RestoreSuffix = "_restore";
    private const string PreRestoreInfix = "_prerestore_";
    private const string TimeFormat = "yyyyMMddHHmmss";
    private const int MaxDatabaseNameLength = 63;

    public async Task RunAsync(RestoreOptions options, RecoveryKeyPair? recovery, CancellationToken cancellationToken)
    {
        using var held = provisioningLock.Acquire(TimeSpan.FromMinutes(AtriumDefaults.LockWaitMinutes));
        var registry = store.Read();
        RegistryGuard.RefuseIfReadFromBackup(store);
        if (registry is null || registry.Removed)
        {
            throw new AtriumToolException(AtriumExitCode.Error, "Atrium is not installed on this computer. Nothing was changed.");
        }

        var app = registry.Apps.FirstOrDefault(entry => entry.Id == options.App.Value)
            ?? throw new AtriumToolException(AtriumExitCode.Error, $"'{options.App.Value}' is not registered on this computer. Register the app first (atrium register-app); nothing was changed.");
        var oldName = app.Database + PreRestoreInfix + time.GetUtcNow().UtcDateTime.ToString(TimeFormat, CultureInfo.InvariantCulture);
        if (oldName.Length > MaxDatabaseNameLength)
        {
            throw new AtriumToolException(AtriumExitCode.Error, $"The database name '{app.Database}' is too long to keep a copy of it. Nothing was changed.");
        }

        if (registry.Apps.Any(entry => entry.Database == app.Database + RestoreSuffix || entry.Database.StartsWith(app.Database + PreRestoreInfix, StringComparison.Ordinal)))
        {
            throw new AtriumToolException(AtriumExitCode.Error, $"Another app uses a database name that the restore of '{app.Id}' needs. Nothing was changed.");
        }

        if (!options.ConfirmAppMade && Path.GetFullPath(options.BackupFile).Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar).Contains(AtriumPaths.AppMadeFolder, StringComparer.OrdinalIgnoreCase))
        {
            throw new AtriumToolException(AtriumExitCode.Error, $"{options.BackupFile} was written by the app itself, not by Atrium. Check it and run again with --confirm-app-made. Nothing was changed.");
        }

        if (!File.Exists(options.BackupFile))
        {
            throw new AtriumToolException(AtriumExitCode.Error, $"{options.BackupFile} does not exist. Nothing was changed.");
        }

        using var backup = opener.Open(options.BackupFile, recovery);
        if (!string.Equals(backup.Reader.Header.App, app.Id, StringComparison.Ordinal))
        {
            throw new AtriumToolException(AtriumExitCode.Error, $"This backup is of '{backup.Reader.Header.App}', not of '{app.Id}'. Nothing was changed.");
        }

        using var holdBackup = backupLock.Acquire(TimeSpan.FromMinutes(AtriumDefaults.BackupLockWaitMinutes));
        var work = Path.Combine(layout.Admin, WorkFolder);
        acl.SetExclusive(work, WindowsAtriumLayout.AdminAcl);
        foreach (var leftover in Directory.EnumerateFiles(work))
        {
            DeleteQuietly(leftover);
        }

        var dumpPath = Path.Combine(work, Guid.NewGuid().ToString("N") + ".dump");
        try
        {
            var counts = ReadSections(backup, dumpPath, out var keyring, out var certificate);
            var restorePassword = PasswordGenerator.New(redactor);
            var superuserPassword = _mode.ReadSuperuserPassword(layout);
            if (superuserPassword.Length > 0)
            {
                redactor.Register(superuserPassword);
            }

            var superuser = adminFactory(registry.Postgres.Port, superuserPassword, NpgsqlPostgresAdmin.MaintenanceDatabase);
            await RestoreAndSwapAsync(registry, app, oldName, dumpPath, counts, restorePassword, superuser, superuserPassword, cancellationToken).ConfigureAwait(false);
            TryPutBackMissingFiles(app, keyring, certificate);
            logger.LogInformation("Restored {App} from {File}; the previous database is kept as {Old}.", app.Id, Path.GetFileName(options.BackupFile), oldName);
        }
        finally
        {
            DeleteQuietly(dumpPath);
        }
    }

    private JsonNode ReadSections(OpenedBackup backup, string dumpPath, out byte[]? keyring, out (byte[] Zip, string Kind)? certificate)
    {
        JsonNode? counts = null;
        keyring = null;
        certificate = null;
        var header = backup.Reader.Header;
        try
        {
            for (var index = 0; index < header.Sections.Count; index++)
            {
                var section = header.Sections[index];
                var key = backup.KeyFor(section.Key) ?? throw new InvalidDataException("The backup has no key for one of its sections.");
                switch (section.Kind)
                {
                    case "dump":
                        using (var dump = new FileStream(dumpPath, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                        {
                            backup.Reader.ExtractSection(index, key, dump);
                        }

                        break;
                    case "counts":
                        counts = JsonNode.Parse(Extract(backup.Reader, index, key));
                        break;
                    case "keyring":
                        keyring = Extract(backup.Reader, index, key);
                        break;
                    case "certificate":
                        certificate = (Extract(backup.Reader, index, key), section.Kind);
                        break;
                }
            }
        }
        catch (Exception failure) when (failure is InvalidDataException or System.Security.Cryptography.CryptographicException or System.Text.Json.JsonException)
        {
            throw new AtriumToolException(AtriumExitCode.RestoreVerificationFailed, $"The backup is damaged: {failure.Message} Nothing was changed.");
        }

        return counts is { } found && File.Exists(dumpPath) && found["rows"] is JsonObject && found["largeObjects"] is JsonValue large && large.TryGetValue<long>(out _)
            ? counts
            : throw new AtriumToolException(AtriumExitCode.RestoreVerificationFailed, "The backup has no dump or no row counts. Nothing was changed.");
    }

    private static byte[] Extract(AtrbakFileReader reader, int index, byte[] key)
    {
        using var buffer = new MemoryStream();
        reader.ExtractSection(index, key, buffer);
        return buffer.ToArray();
    }

    private async Task RestoreAndSwapAsync(
        AtriumRegistry registry, AppEntry app, string oldName, string dumpPath, JsonNode counts, string restorePassword, IPostgresAdmin superuser, string superuserPassword, CancellationToken cancellationToken)
    {
        var restoreDb = app.Database + RestoreSuffix;
        var provisioner = new AppProvisioner(superuser, redactor);
        var dataDir = registry.Postgres.DataDir;
        var swapped = false;
        try
        {
            await superuser.ExecuteAsync(RestoreSql.DropDatabase(restoreDb), cancellationToken).ConfigureAwait(false);
            if (_mode.UsesRestoreRole)
            {
                await superuser.ExecuteAsync(RestoreSql.DropRole, cancellationToken).ConfigureAwait(false);
            }

            await superuser.ExecuteAsync(RestoreSql.CreateDatabase(restoreDb, app.Role), cancellationToken).ConfigureAwait(false);
            foreach (var sql in RestoreSql.Privileges(restoreDb, app.Role))
            {
                await superuser.ExecuteAsync(sql, cancellationToken).ConfigureAwait(false);
            }

            if (_mode.UsesRestoreRole)
            {
                var createRole = _mode.RestoreRoleHasPassword ? RestoreSql.CreateRole(ScramVerifier.Create(restorePassword)) : RestoreSql.CreateRoleWithoutPassword;
                await superuser.ExecuteAsync(createRole, cancellationToken).ConfigureAwait(false);
                await superuser.ExecuteAsync(RestoreSql.GrantAppRole(app.Role), cancellationToken).ConfigureAwait(false);
                if (_mode.ApplyAccess is { } open)
                {
                    await open(registry, restoreDb, superuser, cancellationToken).ConfigureAwait(false);
                }
                else
                {
                    await provisioner.ApplyAccessAsync(
                        dataDir, Databases(registry), cancellationToken,
                        [new HbaEntry(restoreDb, AtriumNames.RestoreRole), new HbaEntry(restoreDb, AtriumNames.AdminRole)]).ConfigureAwait(false);
                }
            }

            try
            {
                await restorer.RestoreAsync(registry.Postgres, restoreDb, app.Role, restorePassword, dumpPath, cancellationToken).ConfigureAwait(false);
            }
            catch (AtriumToolException failure)
            {
                throw new AtriumToolException(AtriumExitCode.RestoreVerificationFailed, $"The dump could not be loaded: {failure.Message} The database was not changed.");
            }

            await superuser.ExecuteAsync(RestoreSql.ResetDatabaseSettings(restoreDb), cancellationToken).ConfigureAwait(false);
            var restored = adminFactory(registry.Postgres.Port, superuserPassword, restoreDb);
            if (_mode.UsesRestoreRole)
            {
                await restored.ExecuteAsync(RestoreSql.ReassignOwned(app.Role), cancellationToken).ConfigureAwait(false);
            }

            await VerifyAsync(restored, counts, cancellationToken).ConfigureAwait(false);
            await SwapAsync(superuser, app.Database, restoreDb, oldName, cancellationToken).ConfigureAwait(false);
            swapped = true;
        }
        finally
        {
            await CleanUpAsync(superuser, provisioner, registry, restoreDb, swapped, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task CleanUpAsync(IPostgresAdmin superuser, AppProvisioner provisioner, AtriumRegistry registry, string restoreDb, bool swapped, CancellationToken cancellationToken)
    {
        if (!swapped)
        {
            await TryAsync(() => superuser.ExecuteAsync(RestoreSql.DropDatabase(restoreDb), CancellationToken.None), $"drop the database {restoreDb}").ConfigureAwait(false);
        }

        if (!_mode.UsesRestoreRole)
        {
            return;
        }

        await TryAsync(() => superuser.ExecuteAsync(RestoreSql.DropRole, CancellationToken.None), $"drop the role {AtriumNames.RestoreRole}").ConfigureAwait(false);
        await TryAsync(
            () => _mode.ApplyAccess is { } close
                ? close(registry, null, superuser, CancellationToken.None)
                : provisioner.ApplyAccessAsync(registry.Postgres.DataDir, Databases(registry), CancellationToken.None),
            "remove the temporary pg_hba lines").ConfigureAwait(false);
    }

    private async Task TryAsync(Func<Task> step, string what)
    {
        try
        {
            await step().ConfigureAwait(false);
        }
        catch (Exception failure) when (failure is not OperationCanceledException)
        {
            logger.LogWarning(failure, "Cleaning up after the restore could not {What}: {Message}", what, ToolText.Clean(failure.Message));
        }
    }

    private static IEnumerable<AppDatabase> Databases(AtriumRegistry registry) =>
        registry.Apps.Select(entry => new AppDatabase(DatabaseName.Parse(entry.Database), entry.Role));

    private static async Task VerifyAsync(IPostgresAdmin restored, JsonNode counts, CancellationToken cancellationToken)
    {
        var actual = new JsonObject();
        foreach (var table in await restored.FirstColumnAsync(RestoreSql.Tables, cancellationToken).ConfigureAwait(false))
        {
            actual[table] = Convert.ToInt64(await restored.ScalarAsync(RestoreSql.CountOf(table), cancellationToken).ConfigureAwait(false), CultureInfo.InvariantCulture);
        }

        var expected = counts["rows"]!.AsObject();
        var mismatches = expected.Select(pair => pair.Key).Union(actual.Select(pair => pair.Key))
            .Where(table => (long?)expected[table] != (long?)actual[table]).ToList();
        var largeObjects = Convert.ToInt64(await restored.ScalarAsync(RestoreSql.LargeObjects, cancellationToken).ConfigureAwait(false), CultureInfo.InvariantCulture);
        if (mismatches.Count > 0 || largeObjects != (long)counts["largeObjects"]!)
        {
            throw new AtriumToolException(
                AtriumExitCode.RestoreVerificationFailed,
                $"The restored data does not match the backup (tables: {ToolText.Clean(string.Join(", ", mismatches))}; large objects {largeObjects} instead of {(long)counts["largeObjects"]!}). The database was not changed.");
        }
    }

    private static async Task SwapAsync(IPostgresAdmin superuser, string database, string restoreDb, string oldName, CancellationToken cancellationToken)
    {
        await superuser.ExecuteAsync(RestoreSql.BlockConnections(database), cancellationToken).ConfigureAwait(false);
        try
        {
            await superuser.ScalarAsync(RestoreSql.TerminateConnections(database), cancellationToken).ConfigureAwait(false);
            await superuser.ExecuteAsync(RestoreSql.Rename(database, oldName), cancellationToken).ConfigureAwait(false);
            try
            {
                await superuser.ExecuteAsync(RestoreSql.Rename(restoreDb, database), cancellationToken).ConfigureAwait(false);
            }
            catch
            {
                await superuser.ExecuteAsync(RestoreSql.Rename(oldName, database), CancellationToken.None).ConfigureAwait(false);
                throw;
            }
        }
        finally
        {
            await superuser.ExecuteAsync(RestoreSql.AllowConnections(database), CancellationToken.None).ConfigureAwait(false);
        }
    }

    private void TryPutBackMissingFiles(AppEntry app, byte[]? keyring, (byte[] Zip, string Kind)? certificate)
    {
        try
        {
            PutBackMissingFiles(app, keyring, certificate);
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or InvalidDataException or AtriumToolException)
        {
            logger.LogWarning(failure, "The database was restored, but the key ring or certificate files could not be put back: {Message}", ToolText.Clean(failure.Message));
        }
    }

    private void PutBackMissingFiles(AppEntry app, byte[]? keyring, (byte[] Zip, string Kind)? certificate)
    {
        if (keyring is not null && app.KeyringDir is { } folder)
        {
            RestoredFiles.PutBackFolder(folder, keyring, acl, logger);
        }

        if (certificate is { } cert && app.KeyringCertFile is { } certFile && app.KeyringCertPasswordFile is { } passwordFile)
        {
            RestoredFiles.PutBackCertificate(certFile, passwordFile, cert.Zip, acl, logger);
        }
    }

    private static void DeleteQuietly(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
        {
        }
    }
}

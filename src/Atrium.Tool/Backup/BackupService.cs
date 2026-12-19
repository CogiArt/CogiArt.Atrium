// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Atrium.Backup.Format.Archive;
using Atrium.Backup.Format.Constants;
using Atrium.Backup.Format.Header;
using Atrium.Backup.Format.Wraps;
using Atrium.Tool.Apps;
using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Ensure;
using Atrium.Tool.Locking;
using Atrium.Tool.Paths;
using Atrium.Tool.Registry;
using Microsoft.Extensions.Logging;

namespace Atrium.Tool.Backup;

/// <summary>
/// <c>atrium backup</c>: for each chosen app one encrypted backup file. The registry is read under the provisioning lock, which is then
/// released, so a dump never blocks an installer; the whole run holds the backup lock instead (never taken while waiting for provisioning).
/// Per app: snapshot (dump and counts from one snapshot), sections (dump, counts, the key ring folder, the certificate and its password),
/// a fresh data key wrapped by the machine key, the recovery public key (when confirmed) and the app key, written to a <c>.partial</c>,
/// read back and checked against the header, then renamed; only then the index is rewritten and old backups of this app are pruned. A
/// failure of one app leaves its older backups and index untouched and the other apps are still backed up; the run then reports exit 1.
/// The last-nightly time is set only when a nightly run succeeded for every app.
/// </summary>
/// <param name="layout">Folders of this installation.</param>
/// <param name="provisioningLock">Held only while the registry is read or written.</param>
/// <param name="backupLock">Serialises backup runs on this machine.</param>
/// <param name="store">The registry.</param>
/// <param name="snapshot">Dump and row counts of one app database.</param>
/// <param name="machineKeys">The machine key ring.</param>
/// <param name="appKeys">The per-app backup keys.</param>
/// <param name="acl">Sets the administrator-only ACL of the work folder.</param>
/// <param name="time">Clock for file names and retention.</param>
/// <param name="logger">Progress log.</param>
/// <param name="secondTarget">Copies the finished files to the optional second target; null (tests) copies nothing.</param>
[System.Runtime.Versioning.SupportedOSPlatform("windows")]
public sealed class BackupService(
    AtriumLayout layout,
    IProvisioningLock provisioningLock,
    IProvisioningLock backupLock,
    IRegistryStore store,
    IDatabaseSnapshot snapshot,
    MachineKeyStore machineKeys,
    AppKeyStore appKeys,
    IAclWriter acl,
    TimeProvider time,
    ILogger<BackupService> logger,
    SecondTargetCopier? secondTarget = null)
{
    private const string WorkFolder = "backup-work";
    private const string PartialSuffix = ".partial";
    private const string DumpSuffix = ".dump";
    private const string CertificateEntry = "certificate";
    private const string PasswordEntry = "password";

    public async Task RunAsync(IReadOnlyList<AppId>? apps, string reason, CancellationToken cancellationToken)
    {
        if (!BackupReasons.All.Contains(reason) || reason == BackupReasons.AppMade)
        {
            throw new AtriumToolException(AtriumExitCode.Usage, $"'{reason}' is not a reason the tool can back up for.");
        }

        var registry = ReadRegistry();
        var copied = await RunWithRegistryAsync(registry, apps, reason, cancellationToken).ConfigureAwait(false);
        if (copied)
        {
            RecordSecondCopy();
        }

        if (reason == BackupReasons.Nightly && apps is null)
        {
            RecordNightlySuccess();
        }
    }

    /// <summary>
    /// The same backup for a caller that already holds the provisioning lock and has read the registry (unregister-app): the lock is not
    /// taken again, only the backup lock, which is always the second lock. Returns true when a second target is configured and every file
    /// reached it (the caller records that once it holds no lock of its own).
    /// </summary>
    public async Task<bool> RunWithRegistryAsync(AtriumRegistry registry, IReadOnlyList<AppId>? apps, string reason, CancellationToken cancellationToken)
    {
        if (!BackupReasons.All.Contains(reason) || reason == BackupReasons.AppMade)
        {
            throw new AtriumToolException(AtriumExitCode.Usage, $"'{reason}' is not a reason the tool can back up for.");
        }

        var wanted = apps is null ? registry.Apps : [.. apps.Select(app => registry.Apps.FirstOrDefault(entry => entry.Id == app.Value)
            ?? throw new AtriumToolException(AtriumExitCode.Error, $"'{app.Value}' is not registered. Nothing was backed up."))];
        var failed = new List<string>();
        var copied = registry.Backup.SecondTargetDir is not null && secondTarget is not null;
        using (backupLock.Acquire(TimeSpan.FromMinutes(AtriumDefaults.BackupLockWaitMinutes)))
        {
            PrepareWorkFolder();
            foreach (var app in wanted)
            {
                try
                {
                    await BackupOneAsync(app, registry, reason, cancellationToken).ConfigureAwait(false);
                }
                catch (Exception failure) when (failure is not OperationCanceledException)
                {
                    logger.LogError(failure, "Backup of {App} failed: {Message}", app.Id, failure.Message);
                    failed.Add(app.Id);
                }

                if (secondTarget is not null && registry.Backup.SecondTargetDir is { } second)
                {
                    copied &= secondTarget.Copy(app.Id, layout.Backups(AppId.Parse(app.Id)), second);
                }
            }
        }


        if (failed.Count > 0)
        {
            throw new AtriumToolException(AtriumExitCode.Error, $"Backup failed for: {string.Join(", ", failed)}. Older backups were left as they are.");
        }

        return copied && wanted.Count > 0;
    }

    private AtriumRegistry ReadRegistry()
    {
        using var held = provisioningLock.Acquire(TimeSpan.FromMinutes(AtriumDefaults.LockWaitMinutes));
        var registry = store.Read();
        RegistryGuard.RefuseIfReadFromBackup(store);
        return registry is null || registry.Removed
            ? throw new AtriumToolException(AtriumExitCode.Error, "Atrium is not installed on this computer. Nothing was backed up.")
            : registry;
    }

    private void RecordSecondCopy()
    {
        using var held = provisioningLock.Acquire(TimeSpan.FromMinutes(AtriumDefaults.LockWaitMinutes));
        if (store.Read() is { Removed: false } current && current.Backup.SecondTargetDir is not null)
        {
            store.Write(current with { Backup = current.Backup with { LastSecondCopy = time.GetUtcNow() } });
        }
    }

    private void RecordNightlySuccess()
    {
        using var held = provisioningLock.Acquire(TimeSpan.FromMinutes(AtriumDefaults.LockWaitMinutes));
        if (store.Read() is { Removed: false } current)
        {
            store.Write(current with { Backup = current.Backup with { LastNightlySuccess = time.GetUtcNow() } });
        }
    }

    private string WorkPath() => Path.Combine(layout.Admin, WorkFolder);

    private void PrepareWorkFolder()
    {
        acl.SetExclusive(WorkPath(), WindowsAtriumLayout.AdminAcl);
        foreach (var leftover in Directory.EnumerateFiles(WorkPath()))
        {
            File.Delete(leftover);
        }
    }

    private async Task BackupOneAsync(AppEntry app, AtriumRegistry registry, string reason, CancellationToken cancellationToken)
    {
        var appId = AppId.Parse(app.Id);
        var folder = layout.Backups(appId);
        PathGuard.EnsureNoReparsePoint(folder);
        if (!Directory.Exists(folder))
        {
            throw new AtriumToolException(AtriumExitCode.Error, $"The backup folder of '{app.Id}' does not exist.");
        }

        var now = time.GetUtcNow();
        var name = new BackupFileName(app.Id, new DateTimeOffset(now.Year, now.Month, now.Day, now.Hour, now.Minute, now.Second, TimeSpan.Zero), reason);
        var final = Path.Combine(folder, name.FileName);
        var partial = final + PartialSuffix;
        var dumpPath = Path.Combine(WorkPath(), Guid.NewGuid().ToString("N") + DumpSuffix);
        List<SectionSource> sources = [];
        try
        {
            if (File.Exists(final))
            {
                throw new AtriumToolException(AtriumExitCode.Error, $"{name.FileName} exists already; the next backup is possible in a second.");
            }

            var result = await snapshot.TakeAsync(app, registry.Postgres, dumpPath, cancellationToken).ConfigureAwait(false);
            var keys = new BackupKeys(app.Id, machineKeys.Current(), appKeys.GetOrCreate(appId), registry.Backup.RecoveryKey);
            var dataKey = RandomNumberGenerator.GetBytes(BackupFormatConstants.KeySizeBytes);
            var certificate = Sources(app, dumpPath, result, sources);
            var certificateKey = certificate ? RandomNumberGenerator.GetBytes(BackupFormatConstants.KeySizeBytes) : null;
            var template = new BackupHeader(
                BackupFormatConstants.HeaderFormatVersion,
                app.Id,
                null,
                name.CreatedAt,
                name.Reason,
                result.PostgresVersion,
                result.DumpToolVersion,
                BackupFormatConstants.ChunkSizeBytes,
                WrapsFor(keys, dataKey, includeApp: true),
                certificateKey is null ? null : WrapsFor(keys, certificateKey, includeApp: false),
                []);
            using (var output = new FileStream(partial, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                AtrbakFileWriter.Write(output, template, dataKey, certificateKey, [.. sources], CreateTemp);
                output.Flush(true);
            }

            Verify(partial, keys.Machine.Key);
            File.Move(partial, final);
            FinishQuietly(folder, app.Id, final, registry.Backup.RetentionDays);
            logger.LogInformation("Backed up {App} as {File}.", app.Id, name.FileName);
        }
        finally
        {
            foreach (var source in sources)
            {
                source.Plaintext.Dispose();
            }

            DeleteQuietly(dumpPath);
            DeleteQuietly(partial);
        }
    }

    private bool Sources(AppEntry app, string dumpPath, SnapshotResult result, List<SectionSource> sources)
    {
        sources.Add(new("dump", AtrbakFileWriter.DataKeyName, new FileStream(dumpPath, FileMode.Open, FileAccess.Read, FileShare.Read, 1, FileOptions.SequentialScan)));
        sources.Add(new("counts", AtrbakFileWriter.DataKeyName, new MemoryStream(result.CountsJson)));
        var packer = new FolderPacker(logger);
        if (app.KeyringDir is { } keyring && Directory.Exists(keyring))
        {
            PathGuard.EnsureNoReparsePoint(keyring);
            sources.Add(new SectionSource("keyring", AtrbakFileWriter.DataKeyName, new MemoryStream(packer.PackFolder(keyring))));
        }

        var certificate = app.KeyringCertFile is { } cert && app.KeyringCertPasswordFile is { } password && File.Exists(cert) && File.Exists(password);
        if (certificate)
        {
            PathGuard.EnsureNoReparsePoint(app.KeyringCertFile!);
            PathGuard.EnsureNoReparsePoint(app.KeyringCertPasswordFile!);
            sources.Add(new SectionSource(
                "certificate", AtrbakFileWriter.CertificateKeyName, new MemoryStream(packer.PackFiles([(CertificateEntry, app.KeyringCertFile!), (PasswordEntry, app.KeyringCertPasswordFile!)]))));
        }

        return certificate;
    }

    private static KeyWraps WrapsFor(BackupKeys keys, byte[] key, bool includeApp)
    {
        var wraps = new List<KeyWrap> { DataKeyWrap.Wrap(WrapKinds.Machine, keys.Machine.Id, keys.Machine.Key, key) };
        if (keys.Recovery is { State: RecoveryKeyState.Confirmed, PublicKey: { } publicKey })
        {
            wraps.Add(RecoveryWrap.Wrap(Convert.FromBase64String(publicKey), key));
        }

        if (includeApp)
        {
            wraps.Add(DataKeyWrap.Wrap(WrapKinds.App, keys.AppId, keys.AppKey, key));
        }

        return new KeyWraps(wraps);
    }

    private Stream CreateTemp() =>
        new FileStream(Path.Combine(WorkPath(), Guid.NewGuid().ToString("N") + ".body"), FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 1, FileOptions.DeleteOnClose);

    private static void Verify(string path, byte[] machineKey)
    {
        using var reader = AtrbakFileReader.Open(File.OpenRead(path));
        var wrap = reader.Header.DataKey.Wraps.First(candidate => candidate.Kind == WrapKinds.Machine);
        var key = DataKeyWrap.Unwrap(wrap, machineKey);
        for (var index = 0; index < reader.Header.Sections.Count; index++)
        {
            if (reader.Header.Sections[index].Key == AtrbakFileWriter.DataKeyName)
            {
                reader.ExtractSection(index, key, Stream.Null);
            }
            else
            {
                var certificateWrap = reader.Header.CertificateKey!.Wraps.First(candidate => candidate.Kind == WrapKinds.Machine);
                reader.ExtractSection(index, DataKeyWrap.Unwrap(certificateWrap, machineKey), Stream.Null);
            }
        }
    }

    private void RewriteIndex(string folder, string app, string verifiedFile)
    {
        var previous = BackupIndexStore.Read(folder, app);
        var rebuilt = BackupIndexStore.Rebuild(folder, app, previous, WrapKindsOf);
        var name = Path.GetFileName(verifiedFile);
        BackupIndexStore.Write(folder, rebuilt with
        {
            Backups = [.. rebuilt.Backups.Select(entry => entry.File == name ? entry with { VerifyState = BackupIndexStore.Verified } : entry)],
        });
    }

    private static IReadOnlyList<string>? WrapKindsOf(string path)
    {
        try
        {
            using var input = File.OpenRead(path);
            var header = HeaderJson.Parse(Atrium.Backup.Format.Header.HeaderCodec.Read(input));
            return [.. header.DataKey.Wraps.Select(wrap => wrap.Kind).Distinct()];
        }
        catch (Exception failure) when (failure is InvalidDataException or IOException or System.Text.Json.JsonException)
        {
            return null;
        }
    }

    private void Prune(string folder, string app, int retentionDays)
    {
        if (!Directory.Exists(folder))
        {
            return;
        }

        PathGuard.EnsureNoReparsePoint(folder);
        var files = new List<BackupFileName>();
        foreach (var path in Directory.EnumerateFiles(folder, "*" + AtriumNames.BackupFileExtension))
        {
            var info = new FileInfo(path);
            if (!info.Attributes.HasFlag(FileAttributes.ReparsePoint) && info.LinkTarget is null && BackupFileName.TryParse(info.Name) is { } parsed && parsed.App == app)
            {
                files.Add(parsed);
            }
        }

        foreach (var expired in BackupRetention.Expired(files, time.GetUtcNow(), retentionDays))
        {
            File.Delete(Path.Combine(folder, expired.FileName));
            logger.LogInformation("Deleted the expired backup {File}.", expired.FileName);
        }
    }

    private void FinishQuietly(string folder, string app, string final, int retentionDays)
    {
        try
        {
            RewriteIndex(folder, app, final);
            Prune(folder, app, retentionDays);
            Prune(Path.Combine(folder, AtriumPaths.AppMadeFolder), app, retentionDays);
            RewriteIndex(folder, app, final);
        }
        catch (Exception failure) when (failure is IOException or UnauthorizedAccessException or System.Text.Json.JsonException or AtriumToolException)
        {
            logger.LogWarning(failure, "The backup {File} was written, but the index or the cleanup of old backups failed: {Message}", Path.GetFileName(final), failure.Message);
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

    private sealed record BackupKeys(string AppId, (string Id, byte[] Key) Machine, byte[] AppKey, RecoveryKeyInfo Recovery);
}

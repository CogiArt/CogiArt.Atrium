// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Globalization;
using Atrium.Backup.Format.Archive;
using Atrium.Backup.Format.Header;
using Atrium.Backup.Format.Recovery;
using Atrium.Backup.Format.Wraps;
using Atrium.Tool.Apps;
using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Ensure;
using Atrium.Tool.Locking;
using Atrium.Tool.Logging;
using Atrium.Tool.Paths;
using Atrium.Tool.Registry;
using Microsoft.Extensions.Logging;

namespace Atrium.Tool.Backup;

/// <summary>
/// Creates the recovery key, or replaces it (<c>atrium rotate-recovery-key</c>, also the setup's interactive step). The key is shown
/// once on the console and never stored; only its public half and fingerprint go to the registry, and only after the administrator typed
/// the last group back. Then every backup in <c>backups\&lt;app&gt;\</c> whose machine wrap this computer can open gets the new recovery
/// wrap (sections untouched, written through a .partial file and checked before it replaces the old file). Files in <c>app-made\</c>
/// are never touched. The report lists what could not be re-wrapped and why.
/// </summary>
/// <param name="layout">Folders of this installation.</param>
/// <param name="provisioningLock">Held only while the registry is read or written.</param>
/// <param name="backupLock">Held while backups are re-wrapped, so no nightly run writes beside it.</param>
/// <param name="store">The registry.</param>
/// <param name="machineKeys">The machine key ring that opens wrap 1.</param>
/// <param name="redactor">Learns the key text so no log line can carry it.</param>
/// <param name="logger">Progress log; it never receives the key.</param>
public sealed class RecoveryKeyService(
    AtriumLayout layout,
    IProvisioningLock provisioningLock,
    IProvisioningLock backupLock,
    IRegistryStore store,
    MachineKeyStore machineKeys,
    SecretRedactor redactor,
    ILogger<RecoveryKeyService> logger)
{
    private const int ConfirmAttempts = 3;
    private const string PartialSuffix = ".partial";

    public RotationReport CreateOrRotate(TextReader input, TextWriter output)
    {
        using var pending = Begin();
        Confirm(pending, input, output);
        var report = Complete(pending, pending.LastGroup);
        output.WriteLine(report.Describe());
        return report;
    }

    /// <summary>
    /// Generates a key and returns it unsaved. Nothing is written until <see cref="Complete"/> receives the last group typed back.
    /// </summary>
    public PendingRecoveryKey Begin()
    {
        var registry = ReadRegistry();
        var pair = RecoveryKeyPair.Generate();
        var text = RecoveryKeyText.Format(pair.Scalar);
        redactor.Register(text);
        return new PendingRecoveryKey(registry, pair, text);
    }

    /// <summary>
    /// Saves the public half and re-wraps the backups, but only when the typed last group matches. Anything else changes nothing.
    /// </summary>
    public RotationReport Complete(PendingRecoveryKey pending, string typedLastGroup)
    {
        if (!pending.Matches(typedLastGroup))
        {
            throw new AtriumToolException(AtriumExitCode.Error, "The key was not confirmed, so no recovery key was created or changed.");
        }

        SaveKey(pending.Pair, pending.Registry.Backup.RecoveryKey.Id);
        logger.LogInformation("Recovery key {Fingerprint} {Action}.", pending.Pair.Fingerprint, pending.ReplacesKey ? "replaced" : "created");
        return Rewrap(pending.Registry, pending.Pair);
    }

    private AtriumRegistry ReadRegistry()
    {
        using var held = provisioningLock.Acquire(TimeSpan.FromMinutes(AtriumDefaults.LockWaitMinutes));
        var registry = store.Read();
        RegistryGuard.RefuseIfReadFromBackup(store);
        return registry is null || registry.Removed
            ? throw new AtriumToolException(AtriumExitCode.Error, "Atrium is not installed on this computer. No recovery key was created.")
            : registry;
    }

    private static void Confirm(PendingRecoveryKey pending, TextReader input, TextWriter output)
    {
        output.WriteLine(pending.ReplacesKey
            ? "This replaces the current recovery key. Backups already copied elsewhere keep the old wrap and still need the OLD key."
            : "Atrium has no recovery key yet.");
        output.WriteLine("The recovery key is as sensitive as a master password. Without it a backup cannot be restored on another computer.");
        output.WriteLine("Write it down or print it and keep it somewhere safe. Atrium does not store it and shows it only now:");
        output.WriteLine();
        output.WriteLine("    " + pending.Text);
        output.WriteLine();
        for (var attempt = 1; attempt <= ConfirmAttempts; attempt++)
        {
            output.Write("Type the last group to confirm that you stored the key: ");
            var typed = input.ReadLine();
            if (typed is null)
            {
                break;
            }

            if (pending.Matches(typed))
            {
                return;
            }
        }

        throw new AtriumToolException(AtriumExitCode.Error, "The key was not confirmed, so no recovery key was created or changed.");
    }

    private void SaveKey(RecoveryKeyPair pair, string? expectedCurrentId)
    {
        using var held = provisioningLock.Acquire(TimeSpan.FromMinutes(AtriumDefaults.LockWaitMinutes));
        var current = store.Read();
        RegistryGuard.RefuseIfReadFromBackup(store);
        if (current is null || current.Removed)
        {
            throw new AtriumToolException(AtriumExitCode.Error, "Atrium is not installed on this computer. No recovery key was created.");
        }

        if (!string.Equals(current.Backup.RecoveryKey.Id, expectedCurrentId, StringComparison.Ordinal))
        {
            throw new AtriumToolException(AtriumExitCode.Error, "The recovery key was changed by another run in the meantime. Nothing was changed; run the command again.");
        }

        store.Write(current with
        {
            Backup = current.Backup with { RecoveryKey = new RecoveryKeyInfo(RecoveryKeyState.Confirmed, pair.Fingerprint, Convert.ToBase64String(pair.PublicKey)) },
        });
    }

    private RotationReport Rewrap(AtriumRegistry registry, RecoveryKeyPair pair)
    {
        var done = new List<string>();
        var left = new List<string>();
        using var held = backupLock.Acquire(TimeSpan.FromMinutes(AtriumDefaults.BackupLockWaitMinutes));
        foreach (var app in registry.Apps)
        {
            var folder = layout.Backups(AppId.Parse(app.Id));
            PathGuard.EnsureNoReparsePoint(folder);
            if (!Directory.Exists(folder))
            {
                continue;
            }

            foreach (var path in Directory.EnumerateFiles(folder, "*" + AtriumNames.BackupFileExtension))
            {
                var name = Path.GetFileName(path);
                if (BackupFileName.TryParse(name) is null || new FileInfo(path).Attributes.HasFlag(FileAttributes.ReparsePoint))
                {
                    left.Add(name);
                    continue;
                }

                (Rewrite(path, pair) ? done : left).Add(name);
            }
        }

        return new RotationReport(done, left, pair.Fingerprint);
    }

    private bool Rewrite(string path, RecoveryKeyPair pair)
    {
        var partial = path + PartialSuffix;
        try
        {
            byte[]? dataKey;
            byte[]? certificateKey;
            using (var source = AtrbakFileReader.Open(UnlockedFile.OpenRead(path)))
            {
                if (source.Header.DataKey.Wraps.Any(wrap => wrap.Kind == WrapKinds.Recovery && wrap.KeyId == pair.Fingerprint))
                {
                    return true;
                }

                dataKey = MachineKeyOf(source.Header.DataKey);
                certificateKey = source.Header.CertificateKey is { } certificate ? MachineKeyOf(certificate) : null;
                if (dataKey is null || (source.Header.CertificateKey is not null && certificateKey is null))
                {
                    return false;
                }

                File.Delete(partial);
                using var output = PrivateFile.CreateNew(partial);
                AtrbakRewrap.Write(
                    source,
                    output,
                    WithRecovery(source.Header.DataKey, pair, dataKey),
                    certificateKey is null ? null : WithRecovery(source.Header.CertificateKey!, pair, certificateKey));
                output.Flush(true);
            }

            using (var check = AtrbakFileReader.Open(UnlockedFile.OpenRead(partial)))
            {
                var wrap = check.Header.DataKey.Wraps.Single(candidate => candidate.Kind == WrapKinds.Recovery);
                if (!RecoveryWrap.Unwrap(wrap, pair.PrivateKey).AsSpan().SequenceEqual(dataKey))
                {
                    throw new InvalidDataException("The new recovery wrap does not open to the data key.");
                }

                if (check.Header.CertificateKey is { } certificateWraps
                    && !RecoveryWrap.Unwrap(certificateWraps.Wraps.Single(candidate => candidate.Kind == WrapKinds.Recovery), pair.PrivateKey).AsSpan().SequenceEqual(certificateKey))
                {
                    throw new InvalidDataException("The new recovery wrap does not open to the certificate key.");
                }
            }

            PrivateFile.TakeModeOf(path, partial);
            File.Move(partial, path, overwrite: true);
            return true;
        }
        catch (Exception failure) when (failure is InvalidDataException or IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidOperationException or NotSupportedException or System.Security.Cryptography.CryptographicException)
        {
            logger.LogWarning(failure, "{File} could not be re-wrapped: {Message}", Path.GetFileName(path), ToolText.Clean(failure.Message));
            return false;
        }
        finally
        {
            try
            {
                File.Delete(partial);
            }
            catch (Exception failure) when (failure is IOException or UnauthorizedAccessException)
            {
            }
        }
    }

    private byte[]? MachineKeyOf(KeyWraps wraps)
    {
        foreach (var wrap in wraps.Wraps.Where(candidate => candidate.Kind == WrapKinds.Machine))
        {
            if (machineKeys.Find(wrap.KeyId) is { } key)
            {
                return DataKeyWrap.Unwrap(wrap, key);
            }
        }

        return null;
    }

    private static KeyWraps WithRecovery(KeyWraps wraps, RecoveryKeyPair pair, byte[] key) =>
        new([.. wraps.Wraps.Where(wrap => wrap.Kind != WrapKinds.Recovery), RecoveryWrap.Wrap(pair.PublicKey, key)]);
}

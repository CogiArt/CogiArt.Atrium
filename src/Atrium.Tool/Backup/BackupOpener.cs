// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Security.Cryptography;
using Atrium.Backup.Format.Archive;
using Atrium.Backup.Format.Header;
using Atrium.Backup.Format.Recovery;
using Atrium.Backup.Format.Wraps;
using Atrium.Tool.Cli;
using Atrium.Tool.Constants;

namespace Atrium.Tool.Backup;

/// <summary>
/// Opens a backup file for the elevated tool and finds its data keys before anything is changed: first through the machine key ring
/// (wrap 1, same computer), otherwise through the recovery key (wrap 2, new computer). A recovery key whose fingerprint is not the
/// one the file was wrapped to, or a file nobody holds a key for, is exit 9; a header or wrap that does not authenticate is exit 10.
/// The app key is never used here.
/// </summary>
/// <param name="machineKeys">The machine key ring of this computer.</param>
public sealed class BackupOpener(MachineKeyStore machineKeys)
{
    public OpenedBackup Open(string path, RecoveryKeyPair? recovery)
    {
        AtrbakFileReader reader;
        try
        {
            reader = AtrbakFileReader.Open(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read));
        }
        catch (Exception failure) when (failure is InvalidDataException or EndOfStreamException)
        {
            throw new AtriumToolException(AtriumExitCode.RestoreVerificationFailed, $"{Path.GetFileName(path)} is not a valid backup file: {failure.Message}");
        }

        try
        {
            var data = KeyOf(reader.Header.DataKey, recovery);
            var certificate = reader.Header.CertificateKey is { } wraps ? KeyOf(wraps, recovery) : null;
            return new OpenedBackup(reader, data, certificate);
        }
        catch
        {
            reader.Dispose();
            throw;
        }
    }

    private byte[] KeyOf(KeyWraps wraps, RecoveryKeyPair? recovery)
    {
        try
        {
            foreach (var wrap in wraps.Wraps.Where(candidate => candidate.Kind == WrapKinds.Machine))
            {
                if (machineKeys.Find(wrap.KeyId) is { } machine)
                {
                    return DataKeyWrap.Unwrap(wrap, machine);
                }
            }

            if (recovery is null)
            {
                throw new AtriumToolException(
                    AtriumExitCode.RecoveryKeyMismatch,
                    "This computer holds no key for this backup. Run the restore again with --recovery-key-prompt and type the recovery key.");
            }

            var recoveryWrap = wraps.Wraps.FirstOrDefault(candidate => candidate.Kind == WrapKinds.Recovery)
                ?? throw new AtriumToolException(AtriumExitCode.RecoveryKeyMismatch, "This backup has no recovery wrap, so no recovery key can open it.");
            return string.Equals(recoveryWrap.KeyId, recovery.Fingerprint, StringComparison.Ordinal)
                ? RecoveryWrap.Unwrap(recoveryWrap, recovery.PrivateKey)
                : throw new AtriumToolException(AtriumExitCode.RecoveryKeyMismatch, "The recovery key does not belong to this backup. Nothing was changed.");
        }
        catch (Exception failure) when (failure is InvalidDataException or CryptographicException)
        {
            throw new AtriumToolException(AtriumExitCode.RestoreVerificationFailed, $"The backup's key wrap does not open: {failure.Message}");
        }
    }
}

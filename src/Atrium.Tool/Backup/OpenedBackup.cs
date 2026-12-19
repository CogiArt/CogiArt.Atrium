// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Backup.Format.Archive;

namespace Atrium.Tool.Backup;

/// <summary>
/// A backup file that is open together with its unwrapped keys; disposing it closes the file and clears the keys.
/// </summary>
/// <param name="Reader">The open file.</param>
/// <param name="DataKey">Key of the dump, counts and key ring sections.</param>
/// <param name="CertificateKey">Key of the certificate section, null when the backup has none.</param>
public sealed record OpenedBackup(AtrbakFileReader Reader, byte[] DataKey, byte[]? CertificateKey) : IDisposable
{
    public byte[]? KeyFor(string keyName) => keyName == AtrbakFileWriter.CertificateKeyName ? CertificateKey : DataKey;

    public void Dispose()
    {
        Reader.Dispose();
        System.Security.Cryptography.CryptographicOperations.ZeroMemory(DataKey);
        if (CertificateKey is not null)
        {
            System.Security.Cryptography.CryptographicOperations.ZeroMemory(CertificateKey);
        }
    }
}

// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Backup.Format.Header;

namespace Atrium.Backup.Format.Archive;

/// <summary>
/// Writes a copy of an open backup with new key wraps: the sections stay exactly as they are (same data keys, same ciphertext), only the
/// header's wrap lists change. Used when the recovery key is replaced.
/// </summary>
public static class AtrbakRewrap
{
    /// <param name="source">The open backup.</param>
    /// <param name="output">Receives the new file.</param>
    /// <param name="dataKey">The new wraps of the data key.</param>
    /// <param name="certificateKey">The new wraps of the certificate key; must be null exactly when the backup has none.</param>
    public static void Write(AtrbakFileReader source, System.IO.Stream output, KeyWraps dataKey, KeyWraps? certificateKey)
    {
        if ((certificateKey is null) != (source.Header.CertificateKey is null))
        {
            throw new InvalidDataException("A backup without a certificate section cannot get a certificate key, and one with it must keep it.");
        }

        var header = source.Header with { DataKey = dataKey, CertificateKey = certificateKey };
        HeaderCodec.Write(output, HeaderJson.Serialize(header));
        source.CopyBodyTo(output);
    }
}

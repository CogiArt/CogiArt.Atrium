// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Security.Cryptography;
using System.Text;
using Atrium.Backup.Format.Constants;

namespace Atrium.Backup.Format.Stream;

/// <summary>
/// The key of one section, derived from the file's random data key with HKDF-SHA256 and the section name as context. Every section of a
/// file therefore has its own key: the 4-byte nonce prefix can never collide across sections, and a section cannot be moved to another
/// section's place or into another file (its data key differs) without failing authentication.
/// </summary>
public static class SectionKey
{
    private const string Context = "atrium-atrbak-v1-section:";

    public static byte[] Derive(ReadOnlySpan<byte> dataKey, string sectionName)
    {
        var derived = new byte[BackupFormatConstants.KeySizeBytes];
        HKDF.DeriveKey(HashAlgorithmName.SHA256, dataKey, derived, salt: ReadOnlySpan<byte>.Empty, info: Encoding.UTF8.GetBytes(Context + sectionName));
        return derived;
    }
}

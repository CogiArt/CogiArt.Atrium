// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Backup.Format.Constants;

namespace Atrium.Backup.Format.Stream;

/// <summary>
/// Size arithmetic of one encrypted section: the nonce prefix, then ceil(plaintext / chunk) chunks (at least one, an empty section has one
/// empty final chunk), each with its tag. A reader that knows the plaintext size therefore knows which chunk is the last.
/// </summary>
public static class SectionLayout
{
    public static long ChunkCount(long plaintextBytes)
    {
        Require(plaintextBytes);
        return plaintextBytes == 0 ? 1 : (plaintextBytes + BackupFormatConstants.ChunkSizeBytes - 1) / BackupFormatConstants.ChunkSizeBytes;
    }

    public static void Require(long plaintextBytes)
    {
        if (plaintextBytes is < 0 or > BackupFormatConstants.MaxSectionBytes)
        {
            throw new InvalidDataException("The backup section size is outside what the format allows.");
        }
    }

    public static long CiphertextBytes(long plaintextBytes) =>
        BackupFormatConstants.NoncePrefixBytes + plaintextBytes + (ChunkCount(plaintextBytes) * BackupFormatConstants.TagSizeBytes);
}

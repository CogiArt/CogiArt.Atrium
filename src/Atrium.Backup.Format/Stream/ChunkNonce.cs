// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Buffers.Binary;
using Atrium.Backup.Format.Constants;

namespace Atrium.Backup.Format.Stream;

/// <summary>
/// The 12-byte GCM nonce of one chunk: the section's random 4-byte prefix followed by the chunk counter, big endian.
/// </summary>
internal static class ChunkNonce
{
    internal static void Fill(Span<byte> nonce, ReadOnlySpan<byte> prefix, long counter)
    {
        prefix.CopyTo(nonce);
        BinaryPrimitives.WriteUInt64BigEndian(nonce[BackupFormatConstants.NoncePrefixBytes..], (ulong)counter);
    }
}

// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

namespace Atrium.Backup.Format.Constants;

/// <summary>
/// Fixed sizes of the .atrbak encryption: 1 MiB chunks, AES-256-GCM with a 12-byte nonce (4-byte random prefix and 8-byte chunk counter)
/// and a 16-byte tag, and the largest header a reader accepts.
/// </summary>
public static class BackupFormatConstants
{
    public const int ChunkSizeBytes = 1024 * 1024;
    public const int KeySizeBytes = 32;
    public const int TagSizeBytes = 16;
    public const int NonceSizeBytes = 12;
    public const int NoncePrefixBytes = 4;
    public const int HeaderLengthBytes = 4;
    public const long MaxSectionBytes = 1024L * 1024 * 1024 * 1024;
    public const int MaxHeaderBytes = 16 * 1024 * 1024;
    public const int CopyBufferBytes = 81920;
    public const int MaxWraps = 16;
    public const int MaxSections = 16;
    public const int HeaderFormatVersion = 1;
    public const byte NormalChunkFlag = 0;
    public const byte FinalChunkFlag = 1;
}

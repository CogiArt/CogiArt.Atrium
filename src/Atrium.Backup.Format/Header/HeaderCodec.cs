// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Buffers.Binary;
using Atrium.Backup.Format.Constants;

namespace Atrium.Backup.Format.Header;

/// <summary>
/// The header frame of an .atrbak file: a 4-byte big-endian length, then that many bytes of JSON. The reader refuses a length above
/// <see cref="BackupFormatConstants.MaxHeaderBytes"/> before it allocates anything, because a backup file can come from an untrusted folder.
/// </summary>
public static class HeaderCodec
{
    public static void Write(System.IO.Stream output, ReadOnlySpan<byte> json)
    {
        if (json.Length > BackupFormatConstants.MaxHeaderBytes)
        {
            throw new ArgumentException("The header is larger than the format allows.", nameof(json));
        }

        Span<byte> length = stackalloc byte[BackupFormatConstants.HeaderLengthBytes];
        BinaryPrimitives.WriteUInt32BigEndian(length, (uint)json.Length);
        output.Write(length);
        output.Write(json);
    }

    public static byte[] Read(System.IO.Stream input)
    {
        Span<byte> prefix = stackalloc byte[BackupFormatConstants.HeaderLengthBytes];
        try
        {
            input.ReadExactly(prefix);
            var length = BinaryPrimitives.ReadUInt32BigEndian(prefix);
            if (length > BackupFormatConstants.MaxHeaderBytes)
            {
                throw new InvalidDataException("The backup header is larger than the format allows.");
            }

            var json = new byte[length];
            input.ReadExactly(json);
            return json;
        }
        catch (EndOfStreamException)
        {
            throw new InvalidDataException("The backup file ends inside its header.");
        }
    }
}

// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Security.Cryptography;
using Atrium.Backup.Format.Constants;

namespace Atrium.Backup.Format.Stream;

/// <summary>
/// Read-only stream that decrypts one section written by <see cref="AtrbakStreamWriter"/>. The reader is told the plaintext size from
/// the header and so knows which chunk is the last: that chunk is opened with the final flag and every other with the normal flag, so a
/// truncated, extended, reordered or altered section fails with <see cref="CryptographicException"/> (a section that ends early with
/// <see cref="InvalidDataException"/>) before its data is returned. Nothing of a chunk is handed out before its tag is verified.
/// </summary>
/// <param name="input">Positioned at the section's nonce prefix; the reader consumes exactly <see cref="SectionLayout.CiphertextBytes"/>.</param>
/// <param name="key">The 256-bit section key.</param>
/// <param name="plaintextBytes">Plaintext size of the section as the header states it.</param>
/// <param name="leaveOpen">Keep <paramref name="input"/> open when this stream is disposed.</param>
public sealed class AtrbakStreamReader(System.IO.Stream input, ReadOnlySpan<byte> key, long plaintextBytes, bool leaveOpen = false) : System.IO.Stream
{
    private readonly AesGcm _cipher = new(key, BackupFormatConstants.TagSizeBytes);
    private readonly long _chunks = SectionLayout.ChunkCount(plaintextBytes);
    private byte[]? _prefix;
    private byte[] _plain = [];
    private int _position;
    private long _next;

    public override bool CanRead => true;

    public override bool CanSeek => false;

    public override bool CanWrite => false;

    public override long Length => plaintextBytes;

    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));

    public override int Read(Span<byte> buffer)
    {
        while (_position == _plain.Length)
        {
            if (_next == _chunks)
            {
                return 0;
            }

            OpenNextChunk();
        }

        var take = Math.Min(buffer.Length, _plain.Length - _position);
        _plain.AsSpan(_position, take).CopyTo(buffer);
        _position += take;
        return take;
    }

    public override void Flush()
    {
    }

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            CryptographicOperations.ZeroMemory(_plain);
            _cipher.Dispose();
            if (!leaveOpen)
            {
                input.Dispose();
            }
        }

        base.Dispose(disposing);
    }

    private void OpenNextChunk()
    {
        _prefix ??= ReadExactly(BackupFormatConstants.NoncePrefixBytes);
        var last = _next == _chunks - 1;
        var plainLength = last ? (int)(plaintextBytes - (_next * BackupFormatConstants.ChunkSizeBytes)) : BackupFormatConstants.ChunkSizeBytes;
        var encrypted = ReadExactly(plainLength);
        var tag = ReadExactly(BackupFormatConstants.TagSizeBytes);
        Span<byte> nonce = stackalloc byte[BackupFormatConstants.NonceSizeBytes];
        ChunkNonce.Fill(nonce, _prefix, _next);
        var plain = new byte[plainLength];
        _cipher.Decrypt(nonce, encrypted, tag, plain, [last ? BackupFormatConstants.FinalChunkFlag : BackupFormatConstants.NormalChunkFlag]);
        _plain = plain;
        _position = 0;
        _next++;
    }

    private byte[] ReadExactly(int length)
    {
        var bytes = new byte[length];
        try
        {
            input.ReadExactly(bytes);
        }
        catch (EndOfStreamException)
        {
            throw new InvalidDataException("The backup section ends before its last chunk.");
        }

        return bytes;
    }
}

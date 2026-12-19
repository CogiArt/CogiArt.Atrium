// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Security.Cryptography;
using Atrium.Backup.Format.Constants;

namespace Atrium.Backup.Format.Stream;

/// <summary>
/// Write-only stream that encrypts what is written into one section: a random 4-byte nonce prefix, then AES-256-GCM chunks of 1 MiB
/// (nonce = prefix + chunk counter, the final-chunk flag as associated data). The last chunk is held back until more data arrives or
/// <see cref="Complete"/> is called, so exactly the final chunk carries the flag; a stream disposed without <see cref="Complete"/> has no
/// final chunk and fails to read. Plaintext size and SHA-256 are available after <see cref="Complete"/> for the header.
/// </summary>
/// <param name="output">Receives the ciphertext.</param>
/// <param name="key">The 256-bit section key.</param>
/// <param name="leaveOpen">Keep <paramref name="output"/> open when this stream is disposed.</param>
public sealed class AtrbakStreamWriter(System.IO.Stream output, ReadOnlySpan<byte> key, bool leaveOpen = false) : System.IO.Stream
{
    private readonly AesGcm _cipher = new(key, BackupFormatConstants.TagSizeBytes);
    private readonly IncrementalHash _hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
    private readonly byte[] _prefix = RandomNumberGenerator.GetBytes(BackupFormatConstants.NoncePrefixBytes);
    private readonly byte[] _chunk = new byte[BackupFormatConstants.ChunkSizeBytes];
    private int _filled;
    private long _counter;
    private bool _prefixWritten;
    private bool _completed;

    public long PlaintextBytes { get; private set; }

    public byte[]? Sha256 { get; private set; }

    public override bool CanRead => false;

    public override bool CanSeek => false;

    public override bool CanWrite => true;

    public override long Length => throw new NotSupportedException();

    public override long Position
    {
        get => throw new NotSupportedException();
        set => throw new NotSupportedException();
    }

    public override void Write(byte[] buffer, int offset, int count) => Write(buffer.AsSpan(offset, count));

    public override void Write(ReadOnlySpan<byte> buffer)
    {
        ObjectDisposedException.ThrowIf(_completed, this);
        _hash.AppendData(buffer);
        PlaintextBytes += buffer.Length;
        while (!buffer.IsEmpty)
        {
            if (_filled == _chunk.Length)
            {
                Emit(BackupFormatConstants.NormalChunkFlag);
            }

            var take = Math.Min(buffer.Length, _chunk.Length - _filled);
            buffer[..take].CopyTo(_chunk.AsSpan(_filled));
            _filled += take;
            buffer = buffer[take..];
        }
    }

    public void Complete()
    {
        ObjectDisposedException.ThrowIf(_completed, this);
        Emit(BackupFormatConstants.FinalChunkFlag);
        Sha256 = _hash.GetHashAndReset();
        _completed = true;
        output.Flush();
    }

    public override void Flush()
    {
    }

    public override int Read(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

    public override void SetLength(long value) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            CryptographicOperations.ZeroMemory(_chunk);
            _cipher.Dispose();
            _hash.Dispose();
            if (!leaveOpen)
            {
                output.Dispose();
            }
        }

        base.Dispose(disposing);
    }

    private void Emit(byte flag)
    {
        if (!_prefixWritten)
        {
            output.Write(_prefix);
            _prefixWritten = true;
        }

        Span<byte> nonce = stackalloc byte[BackupFormatConstants.NonceSizeBytes];
        ChunkNonce.Fill(nonce, _prefix, _counter);
        var encrypted = new byte[_filled];
        Span<byte> tag = stackalloc byte[BackupFormatConstants.TagSizeBytes];
        _cipher.Encrypt(nonce, _chunk.AsSpan(0, _filled), encrypted, tag, [flag]);
        output.Write(encrypted);
        output.Write(tag);
        _counter++;
        _filled = 0;
    }
}

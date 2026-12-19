// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Security.Cryptography;
using Atrium.Backup.Format.Header;
using Atrium.Backup.Format.Stream;

namespace Atrium.Backup.Format.Archive;

/// <summary>
/// Opens an .atrbak file from a seekable stream: reads and validates the header, checks that the file is exactly as long as the header
/// says (no missing or trailing bytes), and hands out the sections one by one. The file may come from an untrusted folder, so nothing in
/// the header is believed before the sections' own authentication has passed.
/// </summary>
public sealed class AtrbakFileReader : IDisposable
{
    private readonly System.IO.Stream _input;
    private readonly bool _leaveOpen;
    private readonly long[] _offsets;
    private readonly long _bodyStart;

    private AtrbakFileReader(System.IO.Stream input, BackupHeader header, long[] offsets, long bodyStart, bool leaveOpen)
    {
        _bodyStart = bodyStart;
        _input = input;
        Header = header;
        _offsets = offsets;
        _leaveOpen = leaveOpen;
    }

    public BackupHeader Header { get; }

    public static AtrbakFileReader Open(System.IO.Stream input, bool leaveOpen = false)
    {
        var header = HeaderJson.Parse(HeaderCodec.Read(input));
        var offsets = new long[header.Sections.Count];
        var position = input.Position;
        var bodyStart = position;
        for (var index = 0; index < offsets.Length; index++)
        {
            offsets[index] = position;
            position += SectionLayout.CiphertextBytes(header.Sections[index].PlaintextBytes);
        }

        if (position != input.Length)
        {
            throw new InvalidDataException("The backup file is shorter or longer than its header says.");
        }

        return new AtrbakFileReader(input, header, offsets, bodyStart, leaveOpen);
    }

    /// <summary>
    /// Copies the encrypted sections, byte for byte, to <paramref name="destination"/>; used when only the header's key wraps change.
    /// </summary>
    public void CopyBodyTo(System.IO.Stream destination)
    {
        _input.Position = _bodyStart;
        _input.CopyTo(destination);
    }

    /// <summary>
    /// Opens section <paramref name="index"/> with the data key or the certificate key (whichever the header names for it).
    /// </summary>
    public AtrbakStreamReader OpenSection(int index, byte[] key)
    {
        var section = Header.Sections[index];
        _input.Position = _offsets[index];
        return new AtrbakStreamReader(_input, SectionKey.Derive(key, section.Kind), section.PlaintextBytes, leaveOpen: true);
    }

    /// <summary>
    /// Reads section <paramref name="index"/> to the end into <paramref name="destination"/> and checks size and SHA-256 against the header.
    /// </summary>
    public void ExtractSection(int index, byte[] key, System.IO.Stream destination)
    {
        var section = Header.Sections[index];
        using var reader = OpenSection(index, key);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[Constants.BackupFormatConstants.CopyBufferBytes];
        int read;
        while ((read = reader.Read(buffer)) > 0)
        {
            hash.AppendData(buffer.AsSpan(0, read));
            destination.Write(buffer.AsSpan(0, read));
        }

        if (!string.Equals(Convert.ToHexStringLower(hash.GetHashAndReset()), section.PlaintextSha256, StringComparison.Ordinal))
        {
            throw new InvalidDataException("A backup section does not match the checksum in its header.");
        }
    }

    public void Dispose()
    {
        if (!_leaveOpen)
        {
            _input.Dispose();
        }
    }
}

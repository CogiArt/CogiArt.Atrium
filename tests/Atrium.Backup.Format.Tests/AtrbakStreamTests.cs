// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Security.Cryptography;
using Atrium.Backup.Format.Constants;
using Atrium.Backup.Format.Header;
using Atrium.Backup.Format.Stream;
using Shouldly;

namespace Atrium.Backup.Format.Tests;

[TestFixture]
public class AtrbakStreamTests
{
    private const int Chunk = BackupFormatConstants.ChunkSizeBytes;
    private static readonly byte[] Key = RandomNumberGenerator.GetBytes(BackupFormatConstants.KeySizeBytes);

    [TestCase(0)]
    [TestCase(1)]
    [TestCase(Chunk - 1)]
    [TestCase(Chunk)]
    [TestCase(Chunk + 1)]
    [TestCase((10 * Chunk) + 1)]
    public void Round_trip_1_byte_1MiB_exact_10MiB_plus_1(int size)
    {
        var plain = RandomNumberGenerator.GetBytes(size);

        var sealedBytes = Seal(plain, out var writer);

        ((long)sealedBytes.Length).ShouldBe(SectionLayout.CiphertextBytes(size));
        writer.PlaintextBytes.ShouldBe(size);
        writer.Sha256.ShouldBe(SHA256.HashData(plain));
        Open(sealedBytes, size).ShouldBe(plain);
    }

    [Test]
    public void Many_small_writes_give_the_same_plaintext_back()
    {
        var plain = RandomNumberGenerator.GetBytes((2 * Chunk) + 5);
        using var output = new MemoryStream();
        using (var writer = new AtrbakStreamWriter(output, Key, leaveOpen: true))
        {
            for (var offset = 0; offset < plain.Length; offset += 777)
            {
                writer.Write(plain, offset, Math.Min(777, plain.Length - offset));
            }

            writer.Complete();
        }

        Open(output.ToArray(), plain.Length).ShouldBe(plain);
    }

    [Test]
    public void Truncated_file_fails_final_flag_check()
    {
        var plain = RandomNumberGenerator.GetBytes((3 * Chunk) + 10);
        var sealedBytes = Seal(plain, out _);
        var firstTwoChunks = sealedBytes[..(int)SectionLayout.CiphertextBytes(2 * Chunk)];

        Should.Throw<CryptographicException>(() => Open(firstTwoChunks, 2 * Chunk));
        Should.Throw<InvalidDataException>(() => Open(firstTwoChunks, plain.Length));
    }

    [Test]
    public void Section_that_is_not_completed_cannot_be_read()
    {
        var plain = RandomNumberGenerator.GetBytes(Chunk + 10);
        using var output = new MemoryStream();
        using (var writer = new AtrbakStreamWriter(output, Key, leaveOpen: true))
        {
            writer.Write(plain);
        }

        Should.Throw<InvalidDataException>(() => Open(output.ToArray(), plain.Length));
    }

    [Test]
    public void Reordered_chunks_fail()
    {
        var plain = RandomNumberGenerator.GetBytes(3 * Chunk);
        var sealedBytes = Seal(plain, out _);
        var span = Chunk + BackupFormatConstants.TagSizeBytes;
        var swapped = sealedBytes.ToArray();
        sealedBytes.AsSpan(BackupFormatConstants.NoncePrefixBytes, span).CopyTo(swapped.AsSpan(BackupFormatConstants.NoncePrefixBytes + span));
        sealedBytes.AsSpan(BackupFormatConstants.NoncePrefixBytes + span, span).CopyTo(swapped.AsSpan(BackupFormatConstants.NoncePrefixBytes));

        Should.Throw<CryptographicException>(() => Open(swapped, plain.Length));
    }

    [Test]
    public void Flipped_bit_fails()
    {
        var plain = RandomNumberGenerator.GetBytes(Chunk + 100);
        var sealedBytes = Seal(plain, out _);
        sealedBytes[BackupFormatConstants.NoncePrefixBytes + 5] ^= 1;

        Should.Throw<CryptographicException>(() => Open(sealedBytes, plain.Length));
    }

    [Test]
    public void Wrong_key_fails()
    {
        var plain = RandomNumberGenerator.GetBytes(100);
        var sealedBytes = Seal(plain, out _);

        Should.Throw<CryptographicException>(() =>
        {
            using var reader = new AtrbakStreamReader(new MemoryStream(sealedBytes), RandomNumberGenerator.GetBytes(BackupFormatConstants.KeySizeBytes), plain.Length);
            reader.CopyTo(System.IO.Stream.Null);
        });
    }

    [Test]
    public void Reader_told_a_shorter_size_than_written_fails()
    {
        var plain = RandomNumberGenerator.GetBytes(Chunk + 100);
        var sealedBytes = Seal(plain, out _);

        Should.Throw<CryptographicException>(() => Open(sealedBytes, plain.Length - 1));
    }

    [TestCase(-1L)]
    [TestCase(long.MinValue)]
    [TestCase(long.MaxValue)]
    [TestCase(BackupFormatConstants.MaxSectionBytes + 1)]
    public void Lying_section_size_is_refused_not_read_as_empty(long claimed)
    {
        var sealedBytes = Seal(RandomNumberGenerator.GetBytes(50), out _);

        Should.Throw<InvalidDataException>(() => Open(sealedBytes, claimed));
        Should.Throw<InvalidDataException>(() => SectionLayout.CiphertextBytes(claimed));
    }

    [Test]
    public void Sections_of_one_file_have_different_keys_so_equal_size_sections_cannot_be_swapped()
    {
        var dataKey = RandomNumberGenerator.GetBytes(BackupFormatConstants.KeySizeBytes);
        var dumpKey = SectionKey.Derive(dataKey, "dump");
        var countsKey = SectionKey.Derive(dataKey, "counts");
        dumpKey.ShouldNotBe(countsKey);
        var plain = RandomNumberGenerator.GetBytes(64);
        using var output = new MemoryStream();
        using (var writer = new AtrbakStreamWriter(output, dumpKey, leaveOpen: true))
        {
            writer.Write(plain);
            writer.Complete();
        }

        Should.Throw<CryptographicException>(() =>
        {
            using var reader = new AtrbakStreamReader(new MemoryStream(output.ToArray()), countsKey, plain.Length);
            reader.CopyTo(System.IO.Stream.Null);
        });
        SectionKey.Derive(dataKey, "dump").ShouldBe(dumpKey);
        SectionKey.Derive(RandomNumberGenerator.GetBytes(BackupFormatConstants.KeySizeBytes), "dump").ShouldNotBe(dumpKey);
    }

    [TestCase(1)]
    [TestCase(100_000)]
    [TestCase(5 * 1024 * 1024)]
    public void Header_any_size_round_trips(int size)
    {
        var json = RandomNumberGenerator.GetBytes(size);
        using var file = new MemoryStream();
        HeaderCodec.Write(file, json);
        file.Position = 0;

        HeaderCodec.Read(file).ShouldBe(json);
        file.Position.ShouldBe(BackupFormatConstants.HeaderLengthBytes + size);
    }

    [Test]
    public void Header_length_above_the_limit_is_refused_before_allocating()
    {
        var file = new MemoryStream([0xFF, 0xFF, 0xFF, 0xFF, 1, 2, 3]);

        Should.Throw<InvalidDataException>(() => HeaderCodec.Read(file));
    }

    [Test]
    public void Header_cut_short_is_an_invalid_file()
    {
        var file = new MemoryStream([0, 0, 0, 9, 1, 2, 3]);

        Should.Throw<InvalidDataException>(() => HeaderCodec.Read(file));
    }

    private static byte[] Seal(byte[] plain, out AtrbakStreamWriter writer)
    {
        var output = new MemoryStream();
        writer = new AtrbakStreamWriter(output, Key, leaveOpen: true);
        writer.Write(plain);
        writer.Complete();
        return output.ToArray();
    }

    private static byte[] Open(byte[] sealedBytes, long plaintextBytes)
    {
        using var reader = new AtrbakStreamReader(new MemoryStream(sealedBytes), Key, plaintextBytes);
        using var plain = new MemoryStream();
        reader.CopyTo(plain);
        return plain.ToArray();
    }
}

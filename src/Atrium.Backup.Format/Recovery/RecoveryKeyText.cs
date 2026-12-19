// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Security.Cryptography;
using System.Text;
using Atrium.Backup.Format.Constants;

namespace Atrium.Backup.Format.Recovery;

/// <summary>
/// The text form of the recovery key's private scalar: 52 base32 characters in 13 groups of four, then a checksum group of four
/// characters (the first 20 bits of SHA-256 over a fixed label and the scalar), 14 groups in all, separated by hyphens. Parsing ignores
/// case, hyphens and spaces and reports a wrong length, a character outside the alphabet or a wrong checksum before any key is used,
/// so a typo is caught at once (chance of a typo passing: 1 in about a million).
/// </summary>
public static class RecoveryKeyText
{
    private const string ChecksumLabel = "atrium-recovery-key-v1";
    private const int GroupLength = 4;
    private const int ChecksumLength = 4;
    private const char Separator = '-';

    public static string Format(ReadOnlySpan<byte> scalar)
    {
        var text = Base32.Encode(scalar) + Checksum(scalar);
        return string.Join(Separator, Enumerable.Range(0, text.Length / GroupLength).Select(index => text.Substring(index * GroupLength, GroupLength)));
    }

    public static byte[] Parse(string typed)
    {
        var text = new string(typed.Where(character => character != Separator && !char.IsWhiteSpace(character)).ToArray()).ToUpperInvariant();
        var dataLength = Base32.Encode(new byte[BackupFormatConstants.KeySizeBytes]).Length;
        if (text.Length != dataLength + ChecksumLength)
        {
            throw new RecoveryKeyFormatException("The recovery key has the wrong length.");
        }

        var scalar = Base32.Decode(text[..dataLength]);
        if (scalar is null || scalar.Length != BackupFormatConstants.KeySizeBytes || Base32.Decode(text[dataLength..]) is null)
        {
            throw new RecoveryKeyFormatException("The recovery key contains a character that is not allowed.");
        }

        if (!string.Equals(Base32.Encode(scalar), text[..dataLength], StringComparison.Ordinal)
            || !string.Equals(Checksum(scalar), text[dataLength..], StringComparison.Ordinal))
        {
            throw new RecoveryKeyFormatException("The recovery key does not match its check group; a character was mistyped.");
        }

        return scalar;
    }

    private static string Checksum(ReadOnlySpan<byte> scalar)
    {
        var hash = SHA256.HashData([.. Encoding.ASCII.GetBytes(ChecksumLabel), .. scalar]);
        return Base32.Encode(hash)[..ChecksumLength];
    }
}

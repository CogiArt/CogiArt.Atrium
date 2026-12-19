// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Security.Cryptography;
using System.Text;
using Atrium.Backup.Format.Constants;
using Atrium.Backup.Format.Header;

namespace Atrium.Backup.Format.Wraps;

/// <summary>
/// Wraps a 256-bit data key under a 256-bit wrapping key with AES-256-GCM (random nonce first, then ciphertext and tag), binding the wrap
/// kind and key id as associated data so a wrap cannot be passed off as another one. Used for the machine key ring and the per-app key.
/// </summary>
public static class DataKeyWrap
{
    public static KeyWrap Wrap(string kind, string keyId, ReadOnlySpan<byte> wrappingKey, ReadOnlySpan<byte> dataKey) =>
        new(kind, keyId, null, Convert.ToBase64String(Seal(wrappingKey, dataKey, Context(kind, keyId))));

    public static byte[] Unwrap(KeyWrap wrap, ReadOnlySpan<byte> wrappingKey) =>
        Open(wrappingKey, FromBase64(wrap.WrappedKey), Context(wrap.Kind, wrap.KeyId));

    internal static byte[] FromBase64(string? text)
    {
        try
        {
            return Convert.FromBase64String(text ?? throw new InvalidDataException("A key wrap is empty."));
        }
        catch (FormatException)
        {
            throw new InvalidDataException("A key wrap is not valid base64.");
        }
    }

    internal static byte[] Context(string kind, string keyId) => Encoding.UTF8.GetBytes(kind + "\n" + keyId);

    internal static byte[] Seal(ReadOnlySpan<byte> wrappingKey, ReadOnlySpan<byte> dataKey, byte[] associatedData)
    {
        var result = new byte[BackupFormatConstants.NonceSizeBytes + dataKey.Length + BackupFormatConstants.TagSizeBytes];
        var nonce = result.AsSpan(0, BackupFormatConstants.NonceSizeBytes);
        RandomNumberGenerator.Fill(nonce);
        using var cipher = new AesGcm(wrappingKey, BackupFormatConstants.TagSizeBytes);
        cipher.Encrypt(nonce, dataKey, result.AsSpan(BackupFormatConstants.NonceSizeBytes, dataKey.Length), result.AsSpan(^BackupFormatConstants.TagSizeBytes), associatedData);
        return result;
    }

    internal static byte[] Open(ReadOnlySpan<byte> wrappingKey, byte[] wrapped, byte[] associatedData)
    {
        var keyLength = wrapped.Length - BackupFormatConstants.NonceSizeBytes - BackupFormatConstants.TagSizeBytes;
        if (keyLength != BackupFormatConstants.KeySizeBytes)
        {
            throw new InvalidDataException("A wrapped key has the wrong size.");
        }

        var key = new byte[keyLength];
        using var cipher = new AesGcm(wrappingKey, BackupFormatConstants.TagSizeBytes);
        cipher.Decrypt(
            wrapped.AsSpan(0, BackupFormatConstants.NonceSizeBytes),
            wrapped.AsSpan(BackupFormatConstants.NonceSizeBytes, keyLength),
            wrapped.AsSpan(^BackupFormatConstants.TagSizeBytes),
            key,
            associatedData);
        return key;
    }
}

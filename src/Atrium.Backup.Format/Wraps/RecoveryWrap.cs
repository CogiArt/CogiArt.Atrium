// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Security.Cryptography;
using System.Text;
using Atrium.Backup.Format.Constants;
using Atrium.Backup.Format.Header;
using Atrium.Backup.Format.Recovery;

namespace Atrium.Backup.Format.Wraps;

/// <summary>
/// Wraps a data key to the recovery public key: a one-time ECDH P-256 key pair, HKDF-SHA256 over the shared secret (context: the key's
/// fingerprint), then AES-256-GCM. Only the holder of the recovery private key can open it, and no secret has to be stored for it.
/// </summary>
public static class RecoveryWrap
{
    private const string KdfContext = "atrium-atrbak-v1-recovery:";

    public static KeyWrap Wrap(ReadOnlySpan<byte> recoveryPublicKey, ReadOnlySpan<byte> dataKey)
    {
        var keyId = RecoveryKeyPair.FingerprintOf(recoveryPublicKey);
        using var recipient = ECDiffieHellman.Create();
        recipient.ImportSubjectPublicKeyInfo(recoveryPublicKey, out _);
        using var ephemeral = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        var wrappingKey = Derive(ephemeral, recipient.PublicKey, keyId);
        var sealedKey = DataKeyWrap.Seal(wrappingKey, dataKey, DataKeyWrap.Context(WrapKinds.Recovery, keyId));
        return new KeyWrap(WrapKinds.Recovery, keyId, Convert.ToBase64String(ephemeral.ExportSubjectPublicKeyInfo()), Convert.ToBase64String(sealedKey));
    }

    public static byte[] Unwrap(KeyWrap wrap, ECDiffieHellman recoveryPrivateKey)
    {
        if (wrap.EphemeralPublicKey is null)
        {
            throw new InvalidDataException("A recovery wrap has no ephemeral key.");
        }

        using var sender = ECDiffieHellman.Create();
        try
        {
            sender.ImportSubjectPublicKeyInfo(DataKeyWrap.FromBase64(wrap.EphemeralPublicKey), out _);
        }
        catch (Exception failure) when (failure is CryptographicException or ArgumentException)
        {
            throw new InvalidDataException("A recovery wrap has no valid ephemeral key.", failure);
        }

        var wrappingKey = Derive(recoveryPrivateKey, sender.PublicKey, wrap.KeyId);
        return DataKeyWrap.Open(wrappingKey, DataKeyWrap.FromBase64(wrap.WrappedKey), DataKeyWrap.Context(WrapKinds.Recovery, wrap.KeyId));
    }

    private static byte[] Derive(ECDiffieHellman own, ECDiffieHellmanPublicKey peer, string keyId)
    {
        var secret = own.DeriveRawSecretAgreement(peer);
        try
        {
            var key = new byte[BackupFormatConstants.KeySizeBytes];
            HKDF.DeriveKey(HashAlgorithmName.SHA256, secret, key, salt: ReadOnlySpan<byte>.Empty, info: Encoding.UTF8.GetBytes(KdfContext + keyId));
            return key;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(secret);
        }
    }
}

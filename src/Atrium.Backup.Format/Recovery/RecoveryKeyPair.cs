// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Security.Cryptography;
using Atrium.Backup.Format.Constants;

namespace Atrium.Backup.Format.Recovery;

/// <summary>
/// The recovery key: an ECDH P-256 key pair. Its private half (the 32-byte scalar) is shown once as text and never stored; only the
/// public half (SubjectPublicKeyInfo) and its fingerprint (first 16 bytes of its SHA-256, base32 in groups of four) stay on disk.
/// </summary>
public sealed class RecoveryKeyPair : IDisposable
{
    private const int FingerprintBytes = 16;
    private const int FingerprintGroup = 4;
    private readonly ECDiffieHellman _key;

    private RecoveryKeyPair(ECDiffieHellman key, byte[] scalar)
    {
        _key = key;
        Scalar = scalar;
        PublicKey = key.ExportSubjectPublicKeyInfo();
    }

    public byte[] PublicKey { get; }

    public byte[] Scalar { get; }

    public string Fingerprint => FingerprintOf(PublicKey);

    public ECDiffieHellman PrivateKey => _key;

    public static RecoveryKeyPair Generate()
    {
        var key = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        return new RecoveryKeyPair(key, key.ExportParameters(true).D!);
    }

    public static RecoveryKeyPair FromScalar(ReadOnlySpan<byte> scalar)
    {
        var parameters = new ECParameters { Curve = ECCurve.NamedCurves.nistP256, D = scalar.ToArray() };
        try
        {
            var key = ECDiffieHellman.Create(parameters);
            return new RecoveryKeyPair(key, scalar.ToArray());
        }
        catch (Exception failure) when (failure is CryptographicException or ArgumentException)
        {
            throw new Recovery.RecoveryKeyFormatException("The recovery key is not a valid key.");
        }
        finally
        {
            CryptographicOperations.ZeroMemory(parameters.D);
        }
    }

    public static string FingerprintOf(ReadOnlySpan<byte> publicKey)
    {
        var text = Base32.Encode(SHA256.HashData(publicKey)[..FingerprintBytes]);
        return string.Join('-', Enumerable.Range(0, (text.Length + FingerprintGroup - 1) / FingerprintGroup).Select(index => text.Substring(index * FingerprintGroup, Math.Min(FingerprintGroup, text.Length - (index * FingerprintGroup)))));
    }

    public void Dispose()
    {
        CryptographicOperations.ZeroMemory(Scalar);
        _key.Dispose();
    }
}

// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace Atrium.Tool.Postgres;

/// <summary>
/// Computes a PostgreSQL SCRAM-SHA-256 password verifier on the client (RFC 5802 / RFC 7677), so a role password reaches the server
/// only as "SCRAM-SHA-256$&lt;iterations&gt;:&lt;salt&gt;$&lt;StoredKey&gt;:&lt;ServerKey&gt;" and never as plain text: a failing statement that
/// PostgreSQL writes to its log carries no usable password. Passwords are Atrium-generated base64url text, for which SASLprep is
/// the identity.
/// </summary>
public static class ScramVerifier
{
    public const string Prefix = "SCRAM-SHA-256$";

    private const int Iterations = 4096;
    private const int SaltBytes = 16;
    private const int KeyBytes = 32;
    private static readonly byte[] ClientKeyLabel = "Client Key"u8.ToArray();
    private static readonly byte[] ServerKeyLabel = "Server Key"u8.ToArray();

    public static string Create(string password) => Create(password, RandomNumberGenerator.GetBytes(SaltBytes), Iterations);

    public static string Create(string password, byte[] salt, int iterations)
    {
        var salted = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(password), salt, iterations, HashAlgorithmName.SHA256, KeyBytes);
        var storedKey = SHA256.HashData(HMACSHA256.HashData(salted, ClientKeyLabel));
        var serverKey = HMACSHA256.HashData(salted, ServerKeyLabel);
        return string.Create(
            CultureInfo.InvariantCulture,
            $"{Prefix}{iterations}:{Convert.ToBase64String(salt)}${Convert.ToBase64String(storedKey)}:{Convert.ToBase64String(serverKey)}");
    }
}

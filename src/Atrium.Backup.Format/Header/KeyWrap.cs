// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Text.Json.Serialization;

namespace Atrium.Backup.Format.Header;

/// <summary>
/// One wrapped copy of a data key in the header.
/// </summary>
/// <param name="Kind">machine, recovery or app (see <see cref="WrapKinds"/>).</param>
/// <param name="KeyId">Which machine key, recovery key fingerprint or app the wrapping key belongs to.</param>
/// <param name="EphemeralPublicKey">Recovery wraps only: base64 SubjectPublicKeyInfo of the one-time ECDH key.</param>
/// <param name="WrappedKey">Base64 of nonce, ciphertext and tag.</param>
public sealed record KeyWrap(
    string Kind,
    string KeyId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? EphemeralPublicKey,
    string WrappedKey);

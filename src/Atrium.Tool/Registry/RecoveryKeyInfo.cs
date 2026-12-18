// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

namespace Atrium.Tool.Registry;

/// <summary>
/// Public side of the recovery key: its state and, once confirmed, its fingerprint and the base64 ECDH P-256 public key.
/// </summary>
public sealed record RecoveryKeyInfo(RecoveryKeyState State, string? Id = null, string? PublicKey = null);

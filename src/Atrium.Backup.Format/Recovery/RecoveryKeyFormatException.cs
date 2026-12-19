// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

namespace Atrium.Backup.Format.Recovery;

/// <summary>
/// The typed recovery key is not a recovery key: wrong length, a character outside the alphabet or a failed checksum.
/// </summary>
/// <param name="message">What is wrong, without the key itself.</param>
public sealed class RecoveryKeyFormatException(string message) : Exception(message);

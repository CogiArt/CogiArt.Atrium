// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

namespace Atrium.Backup.Format.Header;

/// <summary>
/// One encrypted section as the header lists it, in file order.
/// </summary>
/// <param name="Kind">dump, counts, keyring or certificate.</param>
/// <param name="Key">data or certificate: which wrapped key opens the section.</param>
/// <param name="PlaintextBytes">Size of the plaintext; the reader derives the ciphertext size and the last chunk from it.</param>
/// <param name="PlaintextSha256">Lower-case hex SHA-256 of the plaintext.</param>
public sealed record SectionInfo(string Kind, string Key, long PlaintextBytes, string PlaintextSha256);

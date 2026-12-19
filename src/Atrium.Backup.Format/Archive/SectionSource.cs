// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

namespace Atrium.Backup.Format.Archive;

/// <summary>
/// One section to write: its kind, which key seals it (data or certificate) and where its plaintext comes from.
/// </summary>
/// <param name="Kind">dump, counts, keyring or certificate.</param>
/// <param name="Key">data or certificate.</param>
/// <param name="Plaintext">Read to the end.</param>
public sealed record SectionSource(string Kind, string Key, System.IO.Stream Plaintext);

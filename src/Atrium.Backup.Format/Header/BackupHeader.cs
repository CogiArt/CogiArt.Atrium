// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

namespace Atrium.Backup.Format.Header;

/// <summary>
/// The JSON header of an .atrbak file (schema backup-header.v1.json). Keys appear only wrapped; the certificate key never has an app wrap.
/// </summary>
/// <param name="FormatVersion">Always 1.</param>
/// <param name="App">App id.</param>
/// <param name="Instance">Reserved for several instances of one app.</param>
/// <param name="CreatedAt">Time of the snapshot.</param>
/// <param name="Reason">nightly, pre-upgrade, pre-app-update, pre-delete, pre-restore or app-made.</param>
/// <param name="PostgresVersion">Server version the dump came from.</param>
/// <param name="DumpToolVersion">pg_dump version.</param>
/// <param name="ChunkSizeBytes">Always 1 MiB.</param>
/// <param name="DataKey">Wraps of the key behind the dump, counts and key ring sections.</param>
/// <param name="CertificateKey">Wraps (machine, recovery) of the certificate section's own key; null without a certificate.</param>
/// <param name="Sections">Sections in file order.</param>
public sealed record BackupHeader(
    int FormatVersion,
    string App,
    string? Instance,
    DateTimeOffset CreatedAt,
    string Reason,
    string PostgresVersion,
    string DumpToolVersion,
    int ChunkSizeBytes,
    KeyWraps DataKey,
    KeyWraps? CertificateKey,
    IReadOnlyList<SectionInfo> Sections);

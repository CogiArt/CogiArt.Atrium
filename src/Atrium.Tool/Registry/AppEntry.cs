// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Text.Json.Serialization;

namespace Atrium.Tool.Registry;

/// <summary>
/// One registered app: its database, role, service identity, speech client and model needs; key ring entries are paths only.
/// </summary>
/// <param name="Instance">Reserved for several instances of one app per host (F4); always null in the first cut.</param>
/// <param name="ServiceAccount">Account the app's service runs as; it gets read access to the app's secrets and backups.</param>
/// <param name="SttClient">Name of the app's line in the speech client key file.</param>
/// <param name="Models">Speech models the app needs.</param>
/// <param name="KeyringDir">The app's key ring folder, included in its backups.</param>
/// <param name="KeyringCertFile">File of the key ring certificate, read by the nightly task.</param>
/// <param name="KeyringCertPasswordFile">File holding the certificate password, read by the nightly task.</param>
/// <param name="CredentialsDir">The app's --secrets-out target; recorded so no other app's secrets can be written into it.</param>
/// <param name="Shell">Optional UI location for the client shell; absent for apps without a shell page.</param>
public sealed record AppEntry(
    string Id,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] string? Instance,
    string AppVersion,
    string Database,
    string Role,
    string ServiceName,
    string ServiceAccount,
    string SttClient,
    IReadOnlyList<string> Models,
    DateTimeOffset RegisteredAt,
    string AtriumMinVersion,
    string? KeyringDir = null,
    string? KeyringCertFile = null,
    string? KeyringCertPasswordFile = null,
    string? CredentialsDir = null,
    ShellEntry? Shell = null);

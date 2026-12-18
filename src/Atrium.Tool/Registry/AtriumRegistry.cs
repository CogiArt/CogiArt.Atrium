// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Text.Json.Serialization;

namespace Atrium.Tool.Registry;

/// <summary>
/// Content of atrium.json: the single registration store and discovery file of an Atrium installation; holds no secrets.
/// </summary>
/// <param name="SchemaVersion">Registry schema version; a value above the one this tool knows is never overwritten.</param>
/// <param name="AtriumVersion">Version of the Atrium payload last applied by ensure.</param>
/// <param name="InstallId">Identity of this installation, also written into the cluster marker.</param>
/// <param name="Stt">Speech service, null until it is installed.</param>
/// <param name="Apps">Registered apps; their number is the reference count.</param>
/// <param name="Retained">Databases kept after an app uninstall; not counted.</param>
/// <param name="Removed">True after the last app removed Atrium while data was kept.</param>
public sealed record AtriumRegistry(
    int SchemaVersion,
    string AtriumVersion,
    Guid InstallId,
    PostgresSection Postgres,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] SttSection? Stt,
    IReadOnlyList<AppEntry> Apps,
    IReadOnlyList<RetainedEntry> Retained,
    BackupSection Backup,
    bool Removed = false);

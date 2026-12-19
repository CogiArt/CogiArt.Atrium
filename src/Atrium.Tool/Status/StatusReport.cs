// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Registry;

namespace Atrium.Tool.Status;

/// <summary>
/// Result of atrium status. The public form leaves <paramref name="InstallId"/> and <paramref name="DataDir"/> null (omitted in JSON).
/// </summary>
/// <param name="InstallId">Installation id; admin status only.</param>
/// <param name="DataDir">Data folder of the cluster; admin status only.</param>
public sealed record StatusReport(
    string AtriumVersion,
    PostgresStatus Postgres,
    SttStatus? Stt,
    IReadOnlyList<AppStatus> Apps,
    NightlyStatus Nightly,
    RecoveryKeyState RecoveryKeyState,
    Guid? InstallId = null,
    string? DataDir = null,
    SecondTargetStatus? SecondTarget = null);

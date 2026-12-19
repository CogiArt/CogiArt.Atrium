// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

namespace Atrium.Tool.Status;

/// <summary>
/// The optional second backup target: whether one is set, when the last complete copy happened, and whether that is older than the
/// nightly warning limit. Without a target the backups exist on this disk only, and status says so.
/// </summary>
/// <param name="Configured">True when a second target is set.</param>
/// <param name="LastCopy">Time of the last copy that reached every file.</param>
/// <param name="Stale">True when a target is set but the last complete copy is missing or too old.</param>
public sealed record SecondTargetStatus(bool Configured, DateTimeOffset? LastCopy, bool Stale);

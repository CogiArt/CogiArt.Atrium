// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

namespace Atrium.Tool.Ensure;

/// <summary>
/// Options of atrium ensure.
/// </summary>
/// <param name="PayloadDir">Bundled payload folder (payload.json, tool, pgsql).</param>
/// <param name="Language">Setup language as tag or LCID; sets the service display names at the first install only.</param>
/// <param name="AppHint">App id of the calling setup; "distill" runs the old-structure detector.</param>
/// <param name="AllowLegacyDistill">Install beside an old Distill structure (manual move guide).</param>
/// <param name="AskRecoveryKey">Interactive setup: after the install, create the recovery key on this console (--recovery-key interactive). Silent setups leave it out (defer).</param>
/// <param name="Relabel">On a repair or update, set the display names to Language again.</param>
public sealed record EnsureOptions(string PayloadDir, string? Language, string? AppHint, bool AllowLegacyDistill, bool Relabel = false, bool AskRecoveryKey = false);

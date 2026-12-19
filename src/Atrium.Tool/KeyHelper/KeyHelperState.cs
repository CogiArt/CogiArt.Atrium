// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

namespace Atrium.Tool.KeyHelper;

/// <summary>
/// What the key helper may do right now: nothing (not elevated or Atrium missing), only say that a key exists, or create the first key.
/// </summary>
public enum KeyHelperState
{
    NotElevated,
    NotInstalled,
    AlreadyConfirmed,
    ReadyToCreate,
}

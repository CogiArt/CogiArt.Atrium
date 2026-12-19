// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

namespace Atrium.Backup.Format.Header;

/// <summary>
/// The wraps of one key in the header.
/// </summary>
/// <param name="Wraps">At least one wrap.</param>
public sealed record KeyWraps(IReadOnlyList<KeyWrap> Wraps);

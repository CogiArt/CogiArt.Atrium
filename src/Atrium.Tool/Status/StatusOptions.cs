// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

namespace Atrium.Tool.Status;

/// <summary>
/// Options of atrium status.
/// </summary>
/// <param name="PublicOnly">Leave out admin data; needs no elevation.</param>
/// <param name="Json">Write JSON instead of the table.</param>
public sealed record StatusOptions(bool PublicOnly, bool Json);

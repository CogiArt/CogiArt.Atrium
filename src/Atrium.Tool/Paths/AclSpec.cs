// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

namespace Atrium.Tool.Paths;

/// <summary>
/// The complete, protected access list of one folder: who gets full control, modify and read (inherited by everything below).
/// </summary>
/// <param name="OwnerSid">Owner to set; null keeps the current owner (unit tests run without elevation).</param>
public sealed record AclSpec(
    IReadOnlyList<string> FullControlSids,
    IReadOnlyList<string> ModifySids,
    IReadOnlyList<string> ReadSids,
    string? OwnerSid = null);

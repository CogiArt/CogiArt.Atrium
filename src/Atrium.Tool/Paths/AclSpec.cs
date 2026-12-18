// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

namespace Atrium.Tool.Paths;

/// <summary>
/// The complete, protected access list of one folder or file: who gets full control, modify and read (on a folder inherited by
/// everything below) and who may only list the folder itself (not inherited).
/// </summary>
/// <param name="OwnerSid">Owner to set; null keeps the current owner (unit tests run without elevation).</param>
/// <param name="ListSids">May list and read this folder only; nothing below inherits the entry. Ignored for files.</param>
public sealed record AclSpec(
    IReadOnlyList<string> FullControlSids,
    IReadOnlyList<string> ModifySids,
    IReadOnlyList<string> ReadSids,
    string? OwnerSid = null,
    IReadOnlyList<string>? ListSids = null);

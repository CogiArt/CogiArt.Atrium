// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

namespace Atrium.Tool.KeyHelper;

/// <summary>
/// The state the window shows. <paramref name="Fingerprint"/> is set only for <see cref="KeyHelperState.AlreadyConfirmed"/>.
/// </summary>
/// <param name="State">What the helper may do.</param>
/// <param name="Fingerprint">Fingerprint of the existing recovery key.</param>
public sealed record KeyHelperView(KeyHelperState State, string? Fingerprint = null);

// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

namespace Atrium.Tool.Platform.Windows;

/// <summary>
/// Desired configuration of an Atrium Windows service (automatic start, own process).
/// </summary>
/// <param name="DisplayName">Localised display name; null keeps the current one of an existing service.</param>
/// <param name="Description">Localised description; null keeps the current one.</param>
/// <param name="BinaryPathWithArgs">Full command line of the service, paths quoted.</param>
/// <param name="Account">Service account, e.g. NT AUTHORITY\NetworkService or NT SERVICE\AtriumSpeech.</param>
/// <param name="Environment">NAME=value lines of the service environment; null removes it. Readable beyond admins: never a secret.</param>
public sealed record ServiceSpec(
    string Name, string? DisplayName, string? Description, string BinaryPathWithArgs, string Account, IReadOnlyList<string>? Environment = null);

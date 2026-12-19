// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

namespace Atrium.Tool.Status;

/// <summary>
/// The speech service as status shows it: health, port, version from the registry and the models whose folder exists. No path, no key.
/// </summary>
public sealed record SttStatus(ServiceState State, int Port, string Version, IReadOnlyList<string> Models);

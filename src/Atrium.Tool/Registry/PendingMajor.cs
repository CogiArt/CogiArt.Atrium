// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

namespace Atrium.Tool.Registry;

public sealed record PendingMajor(int Major, IReadOnlyList<string> AppsBelow);

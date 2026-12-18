// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

namespace Atrium.Tool.Registry;

public sealed record RetainedEntry(string App, string Database, string Role, DateTimeOffset Since);

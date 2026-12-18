// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

namespace Atrium.Tool.Payload;

public sealed record PostgresPin(string Url, string Sha256, string Root);

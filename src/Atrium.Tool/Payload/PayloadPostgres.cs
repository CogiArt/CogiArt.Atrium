// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

namespace Atrium.Tool.Payload;

public sealed record PayloadPostgres(int Major, string Version, string Sha256);

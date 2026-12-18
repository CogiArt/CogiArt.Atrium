// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

namespace Atrium.Tool.Status;

public sealed record NightlyStatus(DateTimeOffset? LastSuccess, bool Stale);

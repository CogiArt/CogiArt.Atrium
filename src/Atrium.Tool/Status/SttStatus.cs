// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

namespace Atrium.Tool.Status;

public sealed record SttStatus(ServiceState State, int Port, string Version);

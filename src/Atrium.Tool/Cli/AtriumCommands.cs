// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Ensure;
using Atrium.Tool.Status;

namespace Atrium.Tool.Cli;

public sealed record AtriumCommands(Func<EnsureOptions, int> Ensure, Func<StatusOptions, int> Status);

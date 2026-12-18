// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

namespace Atrium.Tool.Processes;

public sealed record ProcessResult(int ExitCode, string Output, string Error);

// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

namespace Atrium.Tool.Registry;

public sealed record BackupSection(string TargetDir, int RetentionDays, RecoveryKeyInfo RecoveryKey, DateTimeOffset? LastNightlySuccess = null, string? SecondTargetDir = null, DateTimeOffset? LastSecondCopy = null);

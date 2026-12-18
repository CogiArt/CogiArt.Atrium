// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

namespace Atrium.Tool.Status;

public sealed record AppStatus(string Id, string Database, DateTimeOffset? LastBackup, BackupState BackupState);

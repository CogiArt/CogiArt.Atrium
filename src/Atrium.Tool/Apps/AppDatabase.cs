// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

namespace Atrium.Tool.Apps;

/// <summary>
/// A registered app's database and the role that may log in to it; one pg_hba.conf line each for the role and the backup role.
/// </summary>
/// <param name="Database">Database of the app.</param>
/// <param name="Role">Login role of the app.</param>
public sealed record AppDatabase(DatabaseName Database, string Role);

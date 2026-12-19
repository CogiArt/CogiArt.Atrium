// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

namespace Atrium.Tool.Apps;

/// <summary>
/// Result of provisioning one app: its role and database, and the new password when one was set (null = unchanged, the app's
/// secrets keep the current one).
/// </summary>
/// <param name="Role">Login role of the app.</param>
/// <param name="Database">Database owned by that role.</param>
/// <param name="NewPassword">Plain password set now (already registered with the redactor), or null when it was kept.</param>
public sealed record AppCredentials(string Role, DatabaseName Database, string? NewPassword)
{
    public override string ToString() => $"{nameof(AppCredentials)} {{ Role = {Role}, Database = {Database}, NewPassword = {(NewPassword is null ? "unchanged" : "set")} }}";
}

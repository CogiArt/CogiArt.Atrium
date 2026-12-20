// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

namespace Atrium.Tool.Apps;

/// <summary>
/// Arguments of <c>atrium register-app</c> (spec §8.6).
/// </summary>
/// <param name="App">App id; also the role, the default database name and the speech client name.</param>
/// <param name="ServiceAccount">The app service's account: a SID, <c>NT SERVICE\&lt;name&gt;</c> or another account name.</param>
/// <param name="ServiceName">Name of the app's service.</param>
/// <param name="SecretsOut">Folder that receives the app's own credentials.</param>
/// <param name="Models">Speech models the app needs; null keeps the registered ones (none for a new app). Only an explicit list is downloaded.</param>
/// <param name="Database">Database name; the app id when null.</param>
/// <param name="KeyringDir">The app's key ring folder, included in its backups.</param>
/// <param name="KeyringCertFile">The key ring certificate file.</param>
/// <param name="KeyringCertPasswordFile">File holding the certificate password; never the password itself.</param>
/// <param name="AtriumMinVersion">Oldest Atrium the app accepts; registration stops with exit 13 when the installed one is older.</param>
/// <param name="AppVersion">Version of the app being installed.</param>
/// <param name="NoModelDownload">Record the models but download nothing.</param>
/// <param name="RotatePassword">Set a new database password even when the app keeps a working one.</param>
public sealed record RegisterAppOptions(
    AppId App,
    string ServiceAccount,
    string ServiceName,
    string SecretsOut,
    IReadOnlyList<string>? Models,
    DatabaseName? Database = null,
    string? KeyringDir = null,
    string? KeyringCertFile = null,
    string? KeyringCertPasswordFile = null,
    string? AppVersion = null,
    bool RotatePassword = false,
    bool NoModelDownload = false,
    string? AtriumMinVersion = null);

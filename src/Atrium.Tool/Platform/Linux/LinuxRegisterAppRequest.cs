// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Apps;

namespace Atrium.Tool.Platform.Linux;

/// <summary>
/// What <c>atrium register-app</c> needs on Linux.
/// </summary>
/// <param name="App">App id.</param>
/// <param name="OsUser">Operating-system user that runs the app; its primary group must have the same name.</param>
/// <param name="ServiceName">Name of the app's unit.</param>
/// <param name="EnvironmentFile">Absolute path of the environment file Atrium writes.</param>
/// <param name="KeyringDir">The app's key ring folder, created and included in its backups.</param>
/// <param name="AppVersion">Version of the app being installed.</param>
/// <param name="AtriumMinVersion">Oldest Atrium the app accepts.</param>
/// <param name="Database">Database name, the app id by default.</param>
public sealed record LinuxRegisterAppRequest(
    AppId App,
    string OsUser,
    string ServiceName,
    string EnvironmentFile,
    string? KeyringDir = null,
    string? AppVersion = null,
    string? AtriumMinVersion = null,
    DatabaseName? Database = null);

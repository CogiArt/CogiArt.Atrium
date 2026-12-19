// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Constants;
using Atrium.Tool.Paths;

namespace Atrium.Tool.Apps;

/// <summary>
/// Creates an app's backup folders: backups\&lt;app&gt;\ (SYSTEM and Administrators full control, the app's service account may only
/// read its own backups) and backups\&lt;app&gt;\app-made\ (the service account may write its safety backups there).
/// </summary>
public static class AppBackupFolders
{
    private static readonly string[] AdministratorsOnly = [WellKnownSids.LocalSystem, WellKnownSids.Administrators];

    public static void Ensure(AtriumLayout layout, AppId app, string serviceSid, IAclWriter acl)
    {
        ServiceSid.Require(serviceSid);
        var appFolder = layout.Backups(app);
        acl.SetExclusive(appFolder, new AclSpec(AdministratorsOnly, [], [serviceSid], WellKnownSids.Administrators));
        acl.SetExclusive(Path.Combine(appFolder, AtriumPaths.AppMadeFolder), new AclSpec(AdministratorsOnly, [serviceSid], [], WellKnownSids.Administrators));
    }
}

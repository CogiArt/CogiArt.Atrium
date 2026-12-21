// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Ensure;

namespace Atrium.Tool.Legacy;

/// <summary>
/// Stops an Auditus setup (app hint "auditus") with exit 6 while the old Auditus structure is present, unless the setup passes
/// <c>--allow-legacy-auditus</c> (the manual move guide does).
/// </summary>
public static class LegacyAuditusGuard
{
    public static void Refuse(EnsureOptions options, ILegacyAuditusDetector detector)
    {
        if (string.Equals(options.AppHint, AtriumNames.AuditusAppId, StringComparison.Ordinal) && !options.AllowLegacyAuditus && detector.IsPresent())
        {
            throw new AtriumToolException(AtriumExitCode.LegacyAuditus, LegacyAuditusDetector.RefusalMessage);
        }
    }
}

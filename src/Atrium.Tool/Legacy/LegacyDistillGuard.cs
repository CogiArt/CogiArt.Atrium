// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Ensure;

namespace Atrium.Tool.Legacy;

/// <summary>
/// Stops a Distill setup (app hint "distill") with exit 6 while the old Distill structure is present, unless the setup passes
/// <c>--allow-legacy-distill</c> (the manual move guide does).
/// </summary>
public static class LegacyDistillGuard
{
    public static void Refuse(EnsureOptions options, ILegacyDistillDetector detector)
    {
        if (string.Equals(options.AppHint, AtriumNames.DistillAppId, StringComparison.Ordinal) && !options.AllowLegacyDistill && detector.IsPresent())
        {
            throw new AtriumToolException(AtriumExitCode.LegacyDistill, LegacyDistillDetector.RefusalMessage);
        }
    }
}

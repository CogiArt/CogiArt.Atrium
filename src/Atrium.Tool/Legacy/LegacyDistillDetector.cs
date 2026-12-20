// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Constants;

namespace Atrium.Tool.Legacy;

/// <summary>
/// Detects the old Distill structure (its own PostgreSQL or speech service, or its data folder below ProgramData; on Linux its
/// configuration folder), which a new Distill setup must not install over (exit 6, manual move guide).
/// </summary>
/// <param name="serviceExists">Tells whether a Windows service of the given name exists.</param>
/// <param name="programDataRoot">ProgramData folder on Windows; unused on Linux.</param>
public sealed class LegacyDistillDetector(Func<string, bool> serviceExists, string programDataRoot) : ILegacyDistillDetector
{
    public const string RefusalMessage = "An old Distill installation with its own database is present. Follow the manual move guide; nothing was changed.";

    public bool IsPresent() =>
        OperatingSystem.IsWindows()
            ? serviceExists(ForeignServiceNames.DistillPostgres)
                || serviceExists(ForeignServiceNames.DistillSpeech)
                || Directory.Exists(Path.Combine(programDataRoot, ForeignServiceNames.DistillDataFolder))
            : Directory.Exists(ForeignServiceNames.LinuxDistillConfigRoot);
}

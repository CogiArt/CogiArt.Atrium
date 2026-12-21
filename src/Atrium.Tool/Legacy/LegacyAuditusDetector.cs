// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Constants;

namespace Atrium.Tool.Legacy;

/// <summary>
/// Detects the old Auditus structure (its own PostgreSQL or speech service, or its data folder below ProgramData; on Linux its
/// configuration folder), which a new Auditus setup must not install over (exit 6, manual move guide).
/// </summary>
/// <param name="serviceExists">Tells whether a Windows service of the given name exists.</param>
/// <param name="programDataRoot">ProgramData folder on Windows; unused on Linux.</param>
public sealed class LegacyAuditusDetector(Func<string, bool> serviceExists, string programDataRoot) : ILegacyAuditusDetector
{
    public const string RefusalMessage = "An old Auditus installation with its own database is present. Follow the manual move guide; nothing was changed.";

    public bool IsPresent() =>
        OperatingSystem.IsWindows()
            ? serviceExists(ForeignServiceNames.AuditusPostgres)
                || serviceExists(ForeignServiceNames.AuditusSpeech)
                || Directory.Exists(Path.Combine(programDataRoot, ForeignServiceNames.AuditusDataFolder))
            : Directory.Exists(ForeignServiceNames.LinuxAuditusConfigRoot);
}

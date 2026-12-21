// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

namespace Atrium.Tool.Constants;

public enum AtriumExitCode
{
    Ok = 0,
    Error = 1,
    Usage = 2,
    LockTimeout = 3,
    AppsRegistered = 4,
    NewerAtrium = 5,
    LegacyAuditus = 6,
    PortProblem = 7,
    Unhealthy = 8,
    RecoveryKeyMismatch = 9,
    RestoreVerificationFailed = 10,
    ModelsNotInstalled = 11,
    RecoveryKeyMissing = 12,
    AtriumTooOld = 13,
}

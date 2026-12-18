// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Globalization;
using System.Runtime.Versioning;
using Atrium.Tool.Constants;
using Atrium.Tool.Paths;

namespace Atrium.Tool.Locking;

/// <summary>
/// Test aid behind the hidden Debug-only command dev-lock-probe: takes the real provisioning lock of the current layout, appends its
/// start and end time (UTC ticks) to a record file and holds the lock for the given time, so a test can prove that two processes
/// never hold it at once.
/// </summary>
[SupportedOSPlatform("windows")]
public static class WindowsLockProbe
{
    public const string MutexName = @"Global\AtriumProvisioning";
    private static readonly TimeSpan Wait = TimeSpan.FromMinutes(1);

    public static int Run(int holdMilliseconds, string recordFile)
    {
        var layout = WindowsLayoutResolver.Current();
        using (new WindowsProvisioningLock(MutexName, layout.LockFile).Acquire(Wait))
        {
            File.AppendAllText(recordFile, "start " + DateTime.UtcNow.Ticks.ToString(CultureInfo.InvariantCulture) + Environment.NewLine);
            Thread.Sleep(holdMilliseconds);
            File.AppendAllText(recordFile, "end " + DateTime.UtcNow.Ticks.ToString(CultureInfo.InvariantCulture) + Environment.NewLine);
        }

        return (int)AtriumExitCode.Ok;
    }
}

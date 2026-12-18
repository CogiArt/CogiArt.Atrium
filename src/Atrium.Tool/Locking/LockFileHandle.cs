// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Cli;
using Atrium.Tool.Constants;

namespace Atrium.Tool.Locking;

/// <summary>
/// Opens the provisioning lock file exclusively (FileShare.None; on Linux .NET takes an flock), retrying until the deadline and
/// then failing with the lock-timeout exit code.
/// </summary>
internal static class LockFileHandle
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(50);

    internal static FileStream Open(string path, DateTime deadlineUtc, TimeSpan wait)
    {
        while (true)
        {
            try
            {
                return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            }
            catch (IOException) when (DateTime.UtcNow < deadlineUtc)
            {
                Thread.Sleep(PollInterval);
            }
            catch (IOException)
            {
                throw Timeout(path, wait);
            }
        }
    }

    internal static AtriumToolException Timeout(string what, TimeSpan wait) =>
        new(AtriumExitCode.LockTimeout, $"Another Atrium provisioning holds {what}; gave up after {wait}.");
}

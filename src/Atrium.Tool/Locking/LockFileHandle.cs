// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Paths;

namespace Atrium.Tool.Locking;

/// <summary>
/// Opens the provisioning lock file exclusively (FileShare.None; on Linux .NET takes an flock), retrying while another holder has it
/// until the deadline and then failing with the lock-timeout exit code; a missing folder or path error fails at once.
/// </summary>
internal static class LockFileHandle
{
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(50);

    internal static FileStream Open(string path, DateTime deadlineUtc, TimeSpan wait)
    {
        PathGuard.EnsureNoReparsePoint(path);
        while (true)
        {
            try
            {
                return new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            }
            catch (IOException failure) when (IsHeldByAnother(failure) && DateTime.UtcNow < deadlineUtc)
            {
                Thread.Sleep(PollInterval);
            }
            catch (IOException failure) when (IsHeldByAnother(failure))
            {
                throw Timeout(path, wait);
            }
        }
    }

    internal static void Validate(TimeSpan wait)
    {
        if (wait < TimeSpan.Zero || wait.TotalMilliseconds > int.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(wait), wait, "The lock wait must be between zero and int.MaxValue milliseconds.");
        }
    }

    private static bool IsHeldByAnother(IOException failure) =>
        failure is not (DirectoryNotFoundException or FileNotFoundException or PathTooLongException or DriveNotFoundException);

    internal static AtriumToolException Timeout(string what, TimeSpan wait) =>
        new(AtriumExitCode.LockTimeout, $"Another Atrium provisioning holds {what}; gave up after {wait}.");
}

// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Paths;

namespace Atrium.Tool.Locking;

/// <summary>
/// Opens the provisioning lock file exclusively (FileShare.None; on Linux .NET takes an flock), retrying while another holder has it
/// until the deadline and then failing with the lock-timeout exit code; a missing folder or path error fails at once. On Unix the
/// file is created for its owner only, and an existing one is narrowed once it is open, because whoever can open it can lock it.
/// </summary>
internal static class LockFileHandle
{
    private const UnixFileMode OwnerOnly = UnixFileMode.UserRead | UnixFileMode.UserWrite;
    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(50);

    internal static FileStream Open(string path, DateTime deadlineUtc, TimeSpan wait)
    {
        PathGuard.EnsureNoReparsePoint(path);
        var options = new FileStreamOptions { Mode = FileMode.OpenOrCreate, Access = FileAccess.ReadWrite, Share = FileShare.None };
        if (!OperatingSystem.IsWindows())
        {
            options.UnixCreateMode = OwnerOnly;
        }

        while (true)
        {
            try
            {
                return OpenOwnerOnly(path, options);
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

    private static FileStream OpenOwnerOnly(string path, FileStreamOptions options)
    {
        var stream = new FileStream(path, options);
        if (!OperatingSystem.IsWindows())
        {
            try
            {
                File.SetUnixFileMode(stream.SafeFileHandle, OwnerOnly);
            }
            catch
            {
                stream.Dispose();
                throw;
            }
        }

        return stream;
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

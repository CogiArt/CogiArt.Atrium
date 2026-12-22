// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Globalization;
using System.Runtime.Versioning;
using Atrium.Tool.Processes;

namespace Atrium.Tool.Platform.Docker;

/// <summary>
/// Owner and mode of files in a mounted volume. The owner is set with <c>chown -h</c> and numeric ids, so a link is never followed
/// and no name of the image's user database is looked up. The mode call follows links: callers use it only on paths they checked in
/// a folder nobody but root can change.
/// </summary>
/// <param name="runner">Runs chown.</param>
[UnsupportedOSPlatform("windows")]
public sealed class UnixPermissions(IProcessRunner runner) : IUnixPermissions
{
    private const string Chown = "chown";
    private const string Stat = "stat";
    private const string FormatOption = "-c";
    private const string OwnerAndMode = "%u %g %a";
    private const string NoDereference = "-h";
    private const string EndOfOptions = "--";
    private static readonly TimeSpan CommandTimeout = TimeSpan.FromMinutes(1);

    public UnixOwnership Read(string path) =>
        UnixOwnership.Parse(runner.Run(Stat, [FormatOption, OwnerAndMode, EndOfOptions, path], CommandTimeout).Output);

    public void SetOwner(string path, UnixAccount account) =>
        runner.Run(Chown, [NoDereference, string.Create(CultureInfo.InvariantCulture, $"+{account.Uid}:+{account.Gid}"), EndOfOptions, path], CommandTimeout);

    public void SetMode(string path, UnixFileMode mode) => File.SetUnixFileMode(path, mode);
}

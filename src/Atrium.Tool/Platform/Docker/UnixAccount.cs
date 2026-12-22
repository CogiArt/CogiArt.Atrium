// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using Atrium.Tool.Cli;
using Atrium.Tool.Constants;

namespace Atrium.Tool.Platform.Docker;

/// <summary>
/// Numeric user and group of an app container, <c>uid[:gid]</c> with the gid defaulting to the uid. Only digits are accepted, never
/// root as user, and never the value that tells chown to leave an owner unchanged.
/// </summary>
/// <param name="Uid">User id.</param>
/// <param name="Gid">Group id.</param>
public sealed record UnixAccount(uint Uid, uint Gid)
{
    private const char Separator = ':';
    private const int MaxParts = 2;
    private const uint RootId = 0;
    private const uint Unchanged = uint.MaxValue;

    public static UnixAccount Root { get; } = new(RootId, RootId);

    public static UnixAccount Parse(string text) =>
        TryParse(text, out var account)
            ? account
            : throw new AtriumToolException(
                AtriumExitCode.Usage,
                "In Docker the service account is the numeric uid[:gid] of the app container, never uid 0. Nothing was changed.");

    public static bool TryParse(string text, [NotNullWhen(true)] out UnixAccount? account)
    {
        var parts = text.Split(Separator);
        account = parts.Length <= MaxParts && TryId(parts[0], out var uid) && uid != RootId && TryId(parts[^1], out var gid)
            ? new UnixAccount(uid, gid)
            : null;
        return account is not null;
    }

    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Uid}{Separator}{Gid}");

    private static bool TryId(string text, out uint id) =>
        uint.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out id) && id != Unchanged;
}

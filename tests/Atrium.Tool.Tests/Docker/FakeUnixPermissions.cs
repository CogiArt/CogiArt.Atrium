// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Platform.Docker;

namespace Atrium.Tool.Tests.Docker;

public sealed class FakeUnixPermissions : IUnixPermissions
{
    private const UnixFileMode Untouched = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute
        | UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute;

    public List<(string Path, string Change)> Calls { get; } = [];

    public Dictionary<string, UnixOwnership> State { get; } = [];

    public Action<string>? OnSetOwner { get; set; }

    public UnixOwnership Read(string path) => State.GetValueOrDefault(path) ?? new UnixOwnership(UnixAccount.Root, Untouched);

    public void SetOwner(string path, UnixAccount account)
    {
        Calls.Add((path, "owner " + account));
        State[path] = Read(path) with { Owner = account };
        OnSetOwner?.Invoke(path);
    }

    public void SetMode(string path, UnixFileMode mode)
    {
        Calls.Add((path, "mode " + Convert.ToString((int)mode, 8)));
        State[path] = Read(path) with { Mode = mode };
    }
}

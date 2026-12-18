// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Paths;

namespace Atrium.Tool.Tests.Support;

public sealed class FakeAclWriter : IAclWriter
{
    public List<(string Path, AclSpec Spec)> Calls { get; } = [];

    public void SetExclusive(string path, AclSpec spec)
    {
        PathGuard.EnsureNoReparsePoint(path);
        Directory.CreateDirectory(path);
        Calls.Add((path, spec));
    }

    public void SetExclusiveFile(string path, AclSpec spec)
    {
        PathGuard.EnsureNoReparsePoint(path);
        Calls.Add((path, spec));
    }
}

// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Platform.Docker;

namespace Atrium.Tool.Tests.Docker;

public sealed class FakeMountTable : IMountTable
{
    public Func<string, bool> Mounted { get; set; } = _ => true;

    public bool IsMountPoint(string path) => Mounted(path);
}

// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Ports;

namespace Atrium.Tool.Tests.Ports;

public sealed class FakePortProbe(params int[] busy) : IPortProbe
{
    public List<int> Probed { get; } = [];

    public bool IsFree(int port)
    {
        Probed.Add(port);
        return !busy.Contains(port);
    }
}

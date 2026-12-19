// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Platform.Linux;

namespace Atrium.Tool.Tests.Linux;

public sealed class FakeSystemd : ISystemd
{
    public Dictionary<string, string> Units { get; } = [];

    public List<string> Enabled { get; } = [];

    public bool UnitExists(string unit) => Units.ContainsKey(unit);

    public void WriteUnit(string unit, string content) => Units[unit] = content;

    public void Enable(string unit) => Enabled.Add(unit);

    public void Start(string unit)
    {
    }

    public void Stop(string unit)
    {
    }

    public bool IsActive(string unit) => Units.ContainsKey(unit);

    public void RemoveUnit(string unit) => Units.Remove(unit);
}

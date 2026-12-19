// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Legacy;
using Atrium.Tool.Platform.Windows;
using Atrium.Tool.Postgres;

namespace Atrium.Tool.Tests.Ensure;

public sealed class FakeServiceManager : IServiceManager
{
    public Dictionary<string, ServiceSpec> Services { get; } = new(StringComparer.OrdinalIgnoreCase);

    public HashSet<string> Running { get; } = new(StringComparer.OrdinalIgnoreCase);

    public List<string> Log { get; } = [];

    public bool Exists(string name) => Services.ContainsKey(name);

    public void CreateOrUpdate(ServiceSpec spec)
    {
        Log.Add("config " + spec.Name);
        Services[spec.Name] = Services.TryGetValue(spec.Name, out var existing)
            ? spec with { DisplayName = spec.DisplayName ?? existing.DisplayName, Description = spec.Description ?? existing.Description }
            : spec;
    }

    public Action<string>? OnStart { get; set; }

    public void Start(string name, TimeSpan timeout)
    {
        Log.Add("start " + name);
        OnStart?.Invoke(name);
        Running.Add(name);
    }

    public Action<string>? OnStop { get; set; }

    public void Stop(string name, TimeSpan timeout)
    {
        Log.Add("stop " + name);
        Running.Remove(name);
        OnStop?.Invoke(name);
    }

    public void Delete(string name)
    {
        Log.Add("delete " + name);
        Services.Remove(name);
        Running.Remove(name);
    }

    public int? ProcessId(string name) => Running.Contains(name) ? 4242 : null;

    public string? BinaryPath(string name) => Services.TryGetValue(name, out var spec) ? spec.BinaryPathWithArgs : null;
}

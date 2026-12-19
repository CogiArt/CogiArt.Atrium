// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Paths;

namespace Atrium.Tool.Tests.Support;

public sealed class FakeAclWriter : IAclWriter
{
    public List<(string Path, AclSpec Spec)> Calls { get; } = [];

    public Action<string>? OnSetExclusive { get; set; }

    public Func<string, bool> Untrusted { get; set; } = _ => false;

    public Func<string, bool> Loose { get; set; } = _ => false;

    public List<string> Events { get; } = [];

    public void LabelHighIntegrity(string path, bool noReadUp) => Events.Add((noReadUp ? "label-nwnr " : "label-nw ") + path);

    public void ResetTree(string path) => Events.Add("reset " + path);

    public void SetExclusive(string path, AclSpec spec)
    {
        PathGuard.EnsureNoReparsePoint(path);
        if (Directory.Exists(path) && Untrusted(path))
        {
            throw new Atrium.Tool.Cli.AtriumToolException(Atrium.Tool.Constants.AtriumExitCode.Error, $"'{path}' belongs to an untrusted owner.");
        }

        Directory.CreateDirectory(path);
        Calls.Add((path, spec));
        Events.Add("set " + path);
        OnSetExclusive?.Invoke(path);
    }

    public void EnsureOnlyTrustedWriters(string path)
    {
        if (Untrusted(path) || Loose(path))
        {
            throw new Atrium.Tool.Cli.AtriumToolException(Atrium.Tool.Constants.AtriumExitCode.Error, $"'{path}' can be written by others.");
        }
    }

    public Func<string, bool> ReplaceableParent { get; set; } = _ => false;

    public void EnsureParentsCannotBeReplaced(string path)
    {
        if (ReplaceableParent(path))
        {
            throw new Atrium.Tool.Cli.AtriumToolException(Atrium.Tool.Constants.AtriumExitCode.Error, $"A parent of '{path}' can be replaced.");
        }
    }

    public void SetExclusiveFile(string path, AclSpec spec)
    {
        PathGuard.EnsureNoReparsePoint(path);
        Calls.Add((path, spec));
    }
}

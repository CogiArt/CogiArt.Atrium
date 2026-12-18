// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Processes;

namespace Atrium.Tool.Tests.Support;

public sealed class FakeProcessRunner : IProcessRunner
{
    public List<(string FileName, IReadOnlyList<string> Arguments)> Calls { get; } = [];

    public Func<string, IReadOnlyList<string>, ProcessResult> Behaviour { get; set; } = (_, _) => new ProcessResult(0, string.Empty, string.Empty);

    public ProcessResult Run(string fileName, IReadOnlyList<string> arguments, TimeSpan timeout)
    {
        Calls.Add((fileName, arguments.ToList()));
        return Behaviour(fileName, arguments);
    }
}

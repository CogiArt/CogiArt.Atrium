// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Legacy;
using Atrium.Tool.Platform.Windows;
using Atrium.Tool.Postgres;

namespace Atrium.Tool.Tests.Ensure;

public sealed class FakePostgresAdmin : IPostgresAdmin
{
    public List<string> Statements { get; } = [];

    public bool FailExecute { get; set; }

    public Func<string, object?> Answer { get; set; } = _ => 1;

    public Action<string>? OnExecute { get; set; }

    public Task ExecuteAsync(string sql, CancellationToken cancellationToken)
    {
        if (FailExecute)
        {
            return Task.FromException(new InvalidOperationException("connection lost"));
        }

        Statements.Add(sql);
        OnExecute?.Invoke(sql);
        return Task.CompletedTask;
    }

    public Task<object?> ScalarAsync(string sql, CancellationToken cancellationToken)
    {
        Statements.Add(sql);
        return Task.FromResult(Answer(sql));
    }
}

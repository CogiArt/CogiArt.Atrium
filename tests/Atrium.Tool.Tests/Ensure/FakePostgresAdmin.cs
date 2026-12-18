// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Legacy;
using Atrium.Tool.Platform.Windows;
using Atrium.Tool.Postgres;

namespace Atrium.Tool.Tests.Ensure;

public sealed class FakePostgresAdmin : IPostgresAdmin
{
    public List<string> Statements { get; } = [];

    public Task ExecuteAsync(string sql, CancellationToken cancellationToken)
    {
        Statements.Add(sql);
        return Task.CompletedTask;
    }

    public Task<object?> ScalarAsync(string sql, CancellationToken cancellationToken)
    {
        Statements.Add(sql);
        return Task.FromResult<object?>(1);
    }
}

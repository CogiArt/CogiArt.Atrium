// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

namespace Atrium.Tool.Postgres;

public interface IPostgresAdmin
{
    Task ExecuteAsync(string sql, CancellationToken cancellationToken);

    Task<object?> ScalarAsync(string sql, CancellationToken cancellationToken);

    Task<IReadOnlyList<string>> FirstColumnAsync(string sql, CancellationToken cancellationToken);
}

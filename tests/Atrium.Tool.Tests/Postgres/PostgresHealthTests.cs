// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Postgres;
using Shouldly;

namespace Atrium.Tool.Tests.Postgres;

[TestFixture]
public class PostgresHealthTests
{
    [Test]
    public async Task Healthy_after_a_few_failed_probes()
    {
        var admin = new FlakyAdmin(failures: 2);

        await PostgresHealth.WaitUntilHealthyAsync(admin, TimeSpan.FromSeconds(5), TimeSpan.FromMilliseconds(10), CancellationToken.None);

        admin.Probes.ShouldBe(3);
    }

    [Test]
    public async Task Never_healthy_exits_8()
    {
        var admin = new FlakyAdmin(failures: int.MaxValue);

        var failure = await Should.ThrowAsync<AtriumToolException>(() =>
            PostgresHealth.WaitUntilHealthyAsync(admin, TimeSpan.FromMilliseconds(200), TimeSpan.FromMilliseconds(10), CancellationToken.None));

        failure.Code.ShouldBe(AtriumExitCode.Unhealthy);
    }

    private sealed class FlakyAdmin(int failures) : IPostgresAdmin
    {
        public int Probes { get; private set; }

        public Task ExecuteAsync(string sql, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<string>> FirstColumnAsync(string sql, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<object?> ScalarAsync(string sql, CancellationToken cancellationToken)
        {
            Probes++;
            return Probes <= failures
                ? Task.FromException<object?>(new InvalidOperationException("the database system is starting up"))
                : Task.FromResult<object?>(1);
        }
    }
}

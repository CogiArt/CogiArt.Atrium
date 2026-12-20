// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Backup;
using Atrium.Tool.Constants;
using Atrium.Tool.Registry;

namespace Atrium.Tool.Restore;

/// <summary>
/// Runs pg_restore (--no-owner, --no-privileges, --exit-on-error, --role=&lt;app role&gt;) as atrium_restore. The password goes through
/// PGPASSWORD, never an argument; any non-zero exit throws.
/// </summary>
/// <param name="tools">Runs the tool.</param>
public sealed class PgRestorer(ToolProcess tools, bool overSocketAsPostgres = false) : IDatabaseRestorer
{
    private const string WindowsRestoreTool = "pg_restore.exe";
    private const string LinuxRestoreTool = "pg_restore";
    private const string SocketFolder = Platform.Linux.LinuxPostgresConf.SocketFolder;
    private const string SocketUser = "postgres";
    private const string PasswordVariable = "PGPASSWORD";

    public async Task RestoreAsync(PostgresSection postgres, string database, string appRole, string restorePassword, string dumpPath, CancellationToken cancellationToken)
    {
        var tool = Path.Combine(postgres.BinDir ?? throw new InvalidOperationException("The registry has no PostgreSQL tool folder."), overSocketAsPostgres ? LinuxRestoreTool : WindowsRestoreTool);
        await tools.RunAsync(
            tool,
            [
                "--no-owner", "--no-privileges", "--exit-on-error", "--no-password", $"--role={appRole}", $"--host={(overSocketAsPostgres ? SocketFolder : AtriumDefaults.LoopbackAddress)}",
                $"--port={postgres.Port}", $"--username={(overSocketAsPostgres ? SocketUser : AtriumNames.RestoreRole)}", $"--dbname={database}", dumpPath,
            ],
            overSocketAsPostgres ? new Dictionary<string, string>() : new Dictionary<string, string> { [PasswordVariable] = restorePassword },
            TimeSpan.FromHours(AtriumDefaults.DumpTimeoutHours),
            cancellationToken).ConfigureAwait(false);
    }
}

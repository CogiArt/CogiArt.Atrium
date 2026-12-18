// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Globalization;
using Atrium.Tool.Constants;
using Atrium.Tool.Logging;
using Atrium.Tool.Paths;
using Atrium.Tool.Processes;
using Atrium.Tool.Secrets;
using Microsoft.Extensions.Logging;

namespace Atrium.Tool.Postgres;

/// <summary>
/// Creates the Atrium PostgreSQL cluster once: superuser password into the admin folder, initdb with a password file in a folder
/// only SYSTEM and the installing account can read (initdb drops the Administrators group from its token, so the account itself
/// needs access), Atrium's postgresql.conf and pg_hba.conf, the final data folder ACL (NetworkService modify) and, last, the
/// ownership marker. A folder that already holds this installation's marker is returned untouched; any other non-empty folder is
/// refused.
/// </summary>
/// <param name="runner">Runs initdb.</param>
/// <param name="acl">Sets the protected folder ACLs.</param>
/// <param name="redactor">Receives the generated superuser password before anything can log it.</param>
/// <param name="time">Source of the marker time.</param>
/// <param name="logger">Progress log (redacted).</param>
/// <param name="installingUserSid">SID of the account running the tool; gets access only while initdb runs.</param>
public sealed class ClusterInitializer(
    IProcessRunner runner,
    IAclWriter acl,
    SecretRedactor redactor,
    TimeProvider time,
    ILogger<ClusterInitializer> logger,
    string installingUserSid)
{
    public const string HbaFileName = "pg_hba.conf";

    private const string InitdbExecutable = "initdb.exe";
    private const string PasswordFolderPrefix = "initdb-";
    private const string PasswordFileName = "password";
    private const string MaintenanceDatabase = "postgres";
    private static readonly TimeSpan InitdbTimeout = TimeSpan.FromMinutes(AtriumDefaults.LockWaitMinutes);

    public static AclSpec DataAcl { get; } =
        new([WellKnownSids.LocalSystem, WellKnownSids.Administrators], [WellKnownSids.NetworkService], [], WellKnownSids.Administrators);

    public ClusterMarker InitializeIfMissing(AtriumLayout layout, string binDir, int port, Guid installId)
    {
        var dataDir = layout.PgData(AtriumDefaults.PostgresMajor);
        PathGuard.EnsureNoReparsePoint(dataDir);
        var existing = ClusterMarker.CheckOwnership(dataDir, installId);
        if (existing is not null)
        {
            logger.LogInformation("The cluster in {DataDir} belongs to this installation; it is kept as it is.", dataDir);
            return existing;
        }

        logger.LogInformation("Creating the PostgreSQL {Major} cluster in {DataDir}.", AtriumDefaults.PostgresMajor, dataDir);
        acl.SetExclusive(layout.Admin, WindowsAtriumLayout.AdminAcl);
        var password = PasswordGenerator.New(redactor);
        SecretFile.Write(Path.Combine(layout.Admin, AtriumPaths.PgSuperuserFile), password);
        acl.SetExclusive(dataDir, DataAcl with { FullControlSids = [.. DataAcl.FullControlSids, installingUserSid] });

        RunInitdb(layout, binDir, dataDir, password);
        PostgresConf.AppendAtriumSettings(dataDir, port);
        File.WriteAllText(Path.Combine(dataDir, HbaFileName), PgHbaWriter.Render([new HbaEntry(MaintenanceDatabase, AtriumNames.AdminRole)]));
        acl.SetExclusive(dataDir, DataAcl);

        var marker = new ClusterMarker(installId, AtriumDefaults.PostgresMajor, time.GetUtcNow());
        marker.Write(dataDir);
        logger.LogInformation("Cluster created on port {Port}.", port);
        return marker;
    }

    private void RunInitdb(AtriumLayout layout, string binDir, string dataDir, string password)
    {
        var passwordFolder = Path.Combine(layout.Admin, PasswordFolderPrefix + Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture));
        try
        {
            acl.SetExclusive(passwordFolder, new AclSpec([WellKnownSids.LocalSystem, installingUserSid], [], [], WellKnownSids.Administrators));
            var passwordFile = Path.Combine(passwordFolder, PasswordFileName);
            SecretFile.Write(passwordFile, password);
            runner.Run(
                Path.Combine(binDir, InitdbExecutable),
                [
                    "-D", dataDir,
                    "-U", AtriumNames.AdminRole,
                    "--pwfile=" + passwordFile,
                    "-E", "UTF8",
                    "--locale-provider=icu",
                    "--icu-locale=und",
                    "--auth=scram-sha-256",
                    "--no-instructions",
                ],
                InitdbTimeout);
        }
        finally
        {
            if (Directory.Exists(passwordFolder))
            {
                Directory.Delete(passwordFolder, true);
            }
        }
    }
}

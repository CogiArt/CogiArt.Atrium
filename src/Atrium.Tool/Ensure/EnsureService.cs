// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Globalization;
using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Localization;
using Atrium.Tool.Locking;
using Atrium.Tool.Logging;
using Atrium.Tool.Paths;
using Atrium.Tool.Payload;
using Atrium.Tool.Platform.Windows;
using Atrium.Tool.Ports;
using Atrium.Tool.Postgres;
using Atrium.Tool.Registry;
using Atrium.Tool.Secrets;
using Microsoft.Extensions.Logging;

namespace Atrium.Tool.Ensure;

/// <summary>
/// atrium ensure on Windows: verifies the payload before anything changes, stops early for an old Distill structure (exit 6) or an
/// older payload (exit 0, "kept newer"), then, under the provisioning lock, installs the program files of the payload version, creates
/// the cluster once on its recorded port (exit 7 when a foreign process holds it), configures and starts AtriumPostgres, waits for
/// health, creates the backup role, writes the "Installed apps" entry and the event source, and writes the registry last.
/// </summary>
/// <param name="layout">Folders of this installation.</param>
/// <param name="rid">Runtime identifier of this machine (win-x64 or win-arm64).</param>
/// <param name="platform">Services, ACLs, ARP entry, event source, legacy detector and port checks.</param>
/// <param name="cluster">Creates the cluster when missing.</param>
/// <param name="adminFactory">Superuser connection for a port and password.</param>
/// <param name="provisioningLock">Serialises all provisioning on this machine.</param>
/// <param name="store">Registry file.</param>
/// <param name="displayNames">Localised service names.</param>
/// <param name="redactor">Receives every secret read here.</param>
/// <param name="output">Standard output for the one-line result.</param>
/// <param name="logger">Progress log (redacted).</param>
public sealed class EnsureService(
    AtriumLayout layout,
    string rid,
    EnsurePlatform platform,
    ClusterInitializer cluster,
    Func<int, string, IPostgresAdmin> adminFactory,
    IProvisioningLock provisioningLock,
    IRegistryStore store,
    DisplayNameTable displayNames,
    SecretRedactor redactor,
    TextWriter output,
    ILogger<EnsureService> logger)
{
    private const string DistillHint = "distill";
    private const string PgCtlExecutable = "pg_ctl.exe";
    private const string ToolFolder = "tool";
    private const string ToolExecutable = "atrium.exe";
    private const string PgsqlFolder = "pgsql";
    private const string BinFolder = "bin";
    private const string RemoveCommand = "remove";
    private const string StagingPrefix = ".staging-";
    private static readonly TimeSpan ServiceTimeout = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan HealthTimeout = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan HealthInterval = TimeSpan.FromMilliseconds(500);

    public async Task<EnsureOutcome> RunAsync(EnsureOptions options, CancellationToken cancellationToken)
    {
        var manifest = PayloadVerifier.Verify(options.PayloadDir, rid);
        if (manifest.Postgres.Major != AtriumDefaults.PostgresMajor)
        {
            throw new AtriumToolException(
                AtriumExitCode.Error,
                $"The payload brings PostgreSQL {manifest.Postgres.Major}; this Atrium runs {AtriumDefaults.PostgresMajor}. A major switch is not supported yet. Nothing was changed.");
        }

        var payloadVersion = PayloadVersion.Parse(manifest.AtriumVersion);
        if (string.Equals(options.AppHint, DistillHint, StringComparison.Ordinal) && !options.AllowLegacyDistill && platform.LegacyDistill.IsPresent())
        {
            throw new AtriumToolException(
                AtriumExitCode.LegacyDistill,
                "An old Distill installation with its own database is present. Follow the manual move guide; nothing was changed.");
        }

        if (!Directory.Exists(layout.Root))
        {
            platform.Acl.SetExclusive(layout.Root, WindowsAtriumLayout.RootAcl);
        }

        using var held = provisioningLock.Acquire(TimeSpan.FromMinutes(AtriumDefaults.LockWaitMinutes));
        var registry = store.Read();
        var active = registry is { Removed: false } ? registry : null;
        if (active is not null && payloadVersion < PayloadVersion.Parse(active.AtriumVersion))
        {
            output.WriteLine($"kept newer Atrium {active.AtriumVersion}");
            logger.LogInformation("Payload {Payload} is older than the installed Atrium {Installed}; nothing was changed.", payloadVersion, active.AtriumVersion);
            return EnsureOutcome.KeptNewer;
        }

        var outcome = active is null ? EnsureOutcome.Installed
            : payloadVersion > PayloadVersion.Parse(active.AtriumVersion) ? EnsureOutcome.Updated
            : EnsureOutcome.Repaired;
        var pending = registry is null ? PendingInstall.Read(layout) : null;
        var recordedPort = registry?.Postgres.Port ?? pending?.Port;
        var port = recordedPort is { } recorded
            ? PortAllocator.Keep(recorded, platform.PortProbe, platform.PortOwner, AtriumNames.PostgresService)
            : PortAllocator.Allocate(AtriumDefaults.PostgresFirstPort, AtriumDefaults.PostgresPortSearchWidth, platform.PortProbe);
        var installId = registry?.InstallId ?? pending?.InstallId ?? Guid.NewGuid();

        PrepareFolders();
        if (registry is null)
        {
            new PendingInstall(installId, port).Write(layout);
        }

        var versionDir = InstallProgramFiles(options.PayloadDir, manifest);
        var binDir = Path.Combine(versionDir, PgsqlFolder, BinFolder);
        cluster.InitializeIfMissing(layout, binDir, port, installId);
        ConfigureService(binDir, options);

        var password = SecretFile.Read(Path.Combine(layout.Admin, AtriumPaths.PgSuperuserFile));
        redactor.Register(password);
        var admin = adminFactory(port, password);
        await PostgresHealth.WaitUntilHealthyAsync(admin, HealthTimeout, HealthInterval, cancellationToken).ConfigureAwait(false);
        await admin.ExecuteAsync(BackupRoleSql.Create, cancellationToken).ConfigureAwait(false);
        await admin.ExecuteAsync(BackupRoleSql.GrantReadAll, cancellationToken).ConfigureAwait(false);

        var tool = Path.Combine(versionDir, ToolFolder, ToolExecutable);
        platform.Arp.Write(new ArpEntry(manifest.AtriumVersion, $"\"{tool}\" {RemoveCommand}", versionDir));
        platform.EventSource.EnsureRegistered();
        store.Write(NextRegistry(registry, manifest, installId, port, binDir));
        platform.Acl.SetExclusiveFile(layout.RegistryFile, WindowsAtriumLayout.RegistryFileAcl);
        PendingInstall.Delete(layout);

        output.WriteLine($"{outcome.ToString().ToLowerInvariant()} Atrium {manifest.AtriumVersion}");
        logger.LogInformation("Atrium {Version} {Outcome}; PostgreSQL on port {Port}.", manifest.AtriumVersion, outcome, port);
        return outcome;
    }

    private void PrepareFolders()
    {
        platform.Acl.SetExclusive(layout.Root, WindowsAtriumLayout.RootAcl);
        foreach (var folder in new[] { layout.Admin, layout.Logs, layout.BackupsRoot, layout.PgDataRoot })
        {
            platform.Acl.SetExclusive(folder, WindowsAtriumLayout.AdminAcl);
        }
    }

    private string InstallProgramFiles(string payloadDir, PayloadManifest manifest)
    {
        var versionDir = layout.ProgramRoot(manifest.AtriumVersion);
        if (Directory.Exists(versionDir))
        {
            try
            {
                PayloadVerifier.VerifyAgainst(versionDir, rid, manifest);
                return versionDir;
            }
            catch (AtriumToolException different)
            {
                logger.LogWarning("The program files in {Folder} differ from the payload ({Problem}); copying them again.", versionDir, different.Message);
                var binaryPath = platform.Services.BinaryPath(AtriumNames.PostgresService);
                if (binaryPath?.Contains(versionDir + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) == true)
                {
                    platform.Services.Stop(AtriumNames.PostgresService, ServiceTimeout);
                }

                Directory.Delete(versionDir, true);
            }
        }

        foreach (var folder in new[] { layout.ProgramBase, layout.VersionsRoot })
        {
            platform.Acl.SetExclusive(folder, WindowsAtriumLayout.ProgramAcl);
        }

        var staging = Path.Combine(layout.VersionsRoot, StagingPrefix + Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture));
        try
        {
            platform.Acl.SetExclusive(staging, WindowsAtriumLayout.ProgramAcl);
            PayloadCopier.Copy(payloadDir, staging, manifest);
            PayloadVerifier.VerifyAgainst(staging, rid, manifest);
            Directory.Move(staging, versionDir);
        }
        finally
        {
            if (Directory.Exists(staging))
            {
                Directory.Delete(staging, true);
            }
        }

        logger.LogInformation("Program files of Atrium {Version} copied to {Folder}.", manifest.AtriumVersion, versionDir);
        return versionDir;
    }

    private void ConfigureService(string binDir, EnsureOptions options)
    {
        var dataDir = layout.PgData(AtriumDefaults.PostgresMajor);
        var binaryPath = $"\"{Path.Combine(binDir, PgCtlExecutable)}\" runservice -N \"{AtriumNames.PostgresService}\" -D \"{dataDir}\" -w";
        var exists = platform.Services.Exists(AtriumNames.PostgresService);
        var names = !exists || options.Relabel ? displayNames.For(options.Language) : null;
        if (exists && !string.Equals(platform.Services.BinaryPath(AtriumNames.PostgresService), binaryPath, StringComparison.OrdinalIgnoreCase))
        {
            platform.Services.Stop(AtriumNames.PostgresService, ServiceTimeout);
        }

        platform.Services.CreateOrUpdate(new ServiceSpec(
            AtriumNames.PostgresService, names?.Postgres, names?.PostgresDescription, binaryPath, AtriumNames.NetworkServiceAccount));
        platform.Services.Start(AtriumNames.PostgresService, ServiceTimeout);
    }

    private AtriumRegistry NextRegistry(AtriumRegistry? previous, PayloadManifest manifest, Guid installId, int port, string binDir)
    {
        var postgres = new PostgresSection(
            AtriumDefaults.PostgresMajor,
            manifest.Postgres.Version,
            port,
            layout.PgData(AtriumDefaults.PostgresMajor),
            previous?.Postgres.FallbackClusters ?? [],
            binDir,
            previous?.Postgres.PendingMajor);
        var backup = previous?.Backup
            ?? new BackupSection(layout.BackupsRoot, AtriumDefaults.BackupRetentionDays, new RecoveryKeyInfo(RecoveryKeyState.Missing));
        return new AtriumRegistry(
            AtriumDefaults.RegistrySchemaVersion,
            manifest.AtriumVersion,
            installId,
            postgres,
            previous?.Stt,
            previous?.Apps ?? [],
            previous?.Retained ?? [],
            backup);
    }
}

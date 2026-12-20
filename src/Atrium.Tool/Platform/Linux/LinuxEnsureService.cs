// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Constants;
using Atrium.Tool.Ensure;
using Atrium.Tool.Locking;
using Atrium.Tool.Paths;
using Atrium.Tool.Ports;
using Atrium.Tool.Postgres;
using Atrium.Tool.Registry;
using Microsoft.Extensions.Logging;

namespace Atrium.Tool.Platform.Linux;

/// <summary>
/// <c>atrium ensure</c> on Debian/Ubuntu: the folders with their modes (<c>/etc/atrium</c> 0755, the admin folder 0700), the own cluster
/// <c>19/atrium</c>, the backup role, the nightly backup timer and, last, the registry (0644, readable by every app). Safe to run again:
/// an existing cluster and registry are kept, the units and the access files are written again.
/// </summary>
/// <param name="layout">Folders of this installation.</param>
/// <param name="atriumVersion">Version of this tool.</param>
/// <param name="provisioner">Creates the cluster and its access files.</param>
/// <param name="systemd">Writes and starts the units.</param>
/// <param name="adminFactory">Connects to the cluster as postgres through the socket.</param>
/// <param name="provisioningLock">Serialises provisioning runs.</param>
/// <param name="store">The registry.</param>
/// <param name="portProbe">Finds a free port for a new cluster.</param>
/// <param name="toolPath">Path of the installed tool, named in the backup unit.</param>
/// <param name="displayNames">Display name table for the unit descriptions.</param>
/// <param name="logger">Progress log.</param>
/// <param name="speech">Sets up the speech service when the payload brings one; null leaves speech alone.</param>
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class LinuxEnsureService(
    AtriumLayout layout,
    string atriumVersion,
    LinuxClusterProvisioner provisioner,
    ISystemd systemd,
    Func<int, IPostgresAdmin> adminFactory,
    IProvisioningLock provisioningLock,
    IRegistryStore store,
    IPortProbe portProbe,
    string toolPath,
    ILogger<LinuxEnsureService> logger,
    LinuxSpeechProvisioner? speech = null)
{
    private const UnixFileMode AdminMode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
    private const UnixFileMode TraverseOnlyMode = AdminMode | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute;
    private const UnixFileMode PublicFolderMode = AdminMode | UnixFileMode.GroupRead | UnixFileMode.GroupExecute | UnixFileMode.OtherRead | UnixFileMode.OtherExecute;
    private const UnixFileMode RegistryMode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead;
    private const string PostgresDescription = "Atrium Database";
    private const string BackupDescription = "Atrium nightly backup";
    private static readonly TimeSpan HealthTimeout = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan HealthInterval = TimeSpan.FromMilliseconds(500);

    public async Task<EnsureOutcome> RunAsync(CancellationToken cancellationToken)
    {
        using var held = provisioningLock.Acquire(TimeSpan.FromMinutes(AtriumDefaults.LockWaitMinutes));
        var registry = store.Read();
        var active = registry is { Removed: false } ? registry : null;
        var kept = registry is null ? null : registry with { Removed = false, Apps = [] };
        var port = kept?.Postgres.Port ?? PortAllocator.Allocate(AtriumDefaults.PostgresFirstPort, AtriumDefaults.PostgresPortSearchWidth, portProbe);
        var installId = kept?.InstallId ?? Guid.NewGuid();

        PrepareFolders();
        provisioner.EnsureCluster(installId, port, PostgresDescription);
        systemd.Start(AtriumNames.PostgresUnitName);
        var admin = adminFactory(port);
        await PostgresHealth.WaitUntilHealthyAsync(admin, HealthTimeout, HealthInterval, cancellationToken).ConfigureAwait(false);
        await LinuxRoleBootstrap.EnsureBackupRoleAsync(admin, cancellationToken).ConfigureAwait(false);
        var version = await ServerVersionAsync(admin, cancellationToken).ConfigureAwait(false);

        systemd.WriteUnit(AtriumNames.BackupService, SystemdUnits.BackupService(BackupDescription, toolPath));
        systemd.WriteUnit(AtriumNames.BackupTimer, SystemdUnits.BackupTimer(BackupDescription));
        systemd.Enable(AtriumNames.BackupTimer);
        systemd.Start(AtriumNames.BackupTimer);

        var stt = await EnsureSpeechAsync(kept?.Stt, cancellationToken).ConfigureAwait(false);
        store.Write(Next(kept, installId, port, version, stt));
        File.SetUnixFileMode(layout.RegistryFile, RegistryMode);
        logger.LogInformation("Atrium {Version} ensured; PostgreSQL on port {Port}.", atriumVersion, port);
        return active is null ? EnsureOutcome.Installed : EnsureOutcome.Repaired;
    }

    private static async Task<string> ServerVersionAsync(IPostgresAdmin admin, CancellationToken cancellationToken)
    {
        var text = Convert.ToString(await admin.ScalarAsync("SHOW server_version", cancellationToken).ConfigureAwait(false), System.Globalization.CultureInfo.InvariantCulture) ?? string.Empty;
        return text.Split(' ')[0];
    }

    private void PrepareFolders()
    {
        Directory.CreateDirectory(layout.Root);
        File.SetUnixFileMode(layout.Root, PublicFolderMode);
        Directory.CreateDirectory(layout.Admin);
        File.SetUnixFileMode(layout.Admin, AdminMode);
        Directory.CreateDirectory(layout.Logs);
        File.SetUnixFileMode(layout.Logs, AdminMode);
        Directory.CreateDirectory(layout.BackupsRoot);
        File.SetUnixFileMode(layout.BackupsRoot, TraverseOnlyMode);
    }

    private async Task<SttSection?> EnsureSpeechAsync(SttSection? previous, CancellationToken cancellationToken)
    {
        var folder = Path.Combine(layout.ProgramBase, AtriumDefaults.SttPayloadFolder);
        var executable = Path.Combine(folder, ForeignServiceNames.SpeechLinuxExecutable);
        var versionFile = Path.Combine(folder, AtriumDefaults.SttVersionFile);
        if (speech is null || !File.Exists(executable) || !File.Exists(versionFile))
        {
            return previous;
        }

        var version = (await File.ReadAllTextAsync(versionFile, cancellationToken).ConfigureAwait(false)).Trim();
        return await speech.EnsureAsync(executable, version, previous, cancellationToken).ConfigureAwait(false);
    }

    private AtriumRegistry Next(AtriumRegistry? previous, Guid installId, int port, string postgresVersion, SttSection? stt)
    {
        var major = AtriumDefaults.PostgresMajor;
        var postgres = new PostgresSection(
            major, postgresVersion, port, layout.PgData(major), previous?.Postgres.FallbackClusters ?? [], provisioner.BinDir(major), previous?.Postgres.PendingMajor);
        var backup = previous?.Backup
            ?? new BackupSection(layout.BackupsRoot, AtriumDefaults.BackupRetentionDays, new RecoveryKeyInfo(RecoveryKeyState.Missing));
        return new AtriumRegistry(
            AtriumDefaults.RegistrySchemaVersion, atriumVersion, installId, postgres, stt, previous?.Apps ?? [], previous?.Retained ?? [], backup);
    }
}

// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Globalization;
using System.Text;
using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Paths;
using Atrium.Tool.Postgres;
using Atrium.Tool.Processes;
using Microsoft.Extensions.Logging;

namespace Atrium.Tool.Platform.Linux;

/// <summary>
/// Creates Atrium's own PostgreSQL cluster <c>19/atrium</c> on Debian/Ubuntu once: <c>pg_createcluster --start-conf manual</c> (the
/// distribution's <c>main</c> cluster is never touched), Atrium's settings, a rendered <c>pg_hba.conf</c> and <c>pg_ident.conf</c>
/// (peer authentication through the map), the ownership marker, then its own unit. A cluster folder that exists but has no marker of
/// this installation, or a configuration folder without a data folder, is refused and left untouched. The configuration folder belongs
/// to postgres, so modes are set on the open file and owners without following a link.
/// </summary>
/// <param name="layout">Folders of this installation.</param>
/// <param name="runner">Runs pg_createcluster and chown.</param>
/// <param name="systemd">Writes and starts the cluster's unit.</param>
/// <param name="time">Source of the marker time.</param>
/// <param name="logger">Progress log.</param>
/// <param name="configRoot">Folder that holds the cluster configurations; production uses /etc/postgresql.</param>
/// <param name="binRoot">Folder that holds the PostgreSQL versions; production uses /usr/lib/postgresql.</param>
public sealed class LinuxClusterProvisioner(
    AtriumLayout layout,
    IProcessRunner runner,
    ISystemd systemd,
    TimeProvider time,
    ILogger<LinuxClusterProvisioner> logger,
    string configRoot = LinuxClusterProvisioner.ProductionConfigRoot,
    string binRoot = LinuxClusterProvisioner.ProductionBinRoot)
{
    public const string ProductionConfigRoot = "/etc/postgresql";
    public const string ProductionBinRoot = "/usr/lib/postgresql";
    public const string PostgresOsUser = "postgres";
    private const string CreateCluster = "pg_createcluster";
    private const string Chown = "chown";
    private const string PostgresOwner = "postgres:postgres";
    private const string NoFollow = "-h";
    private const UnixFileMode AccessFileMode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead;
    private const UnixFileMode SettingsFileMode = AccessFileMode | UnixFileMode.OtherRead;
    private const string BinFolder = "bin";
    private const string Hba = "pg_hba.conf";
    private const string Ident = "pg_ident.conf";
    private const string ConfFile = "postgresql.conf";
    private static readonly TimeSpan CommandTimeout = TimeSpan.FromMinutes(5);

    public string ConfigDir(int major) => Path.Combine(configRoot, major.ToString(CultureInfo.InvariantCulture), AtriumNames.LinuxClusterName);

    public string BinDir(int major) => Path.Combine(binRoot, major.ToString(CultureInfo.InvariantCulture), BinFolder);

    public bool EnsureCluster(Guid installId, int port, string unitDescription)
    {
        var major = AtriumDefaults.PostgresMajor;
        var dataDir = layout.PgData(major);
        var configDir = ConfigDir(major);
        var created = false;
        if (ClusterMarker.CheckOwnership(dataDir, installId) is null)
        {
            if (Directory.Exists(configDir))
            {
                throw new AtriumToolException(AtriumExitCode.Error, $"{configDir} exists without an Atrium data folder; it is not touched.");
            }

            Run(CreateCluster, major.ToString(CultureInfo.InvariantCulture), AtriumNames.LinuxClusterName, "--start-conf", "manual", "--port", port.ToString(CultureInfo.InvariantCulture));
            var settings = Path.Combine(configDir, ConfFile);
            var settingsMode = OperatingSystem.IsWindows() ? SettingsFileMode : File.GetUnixFileMode(settings);
            WriteConfig(settings, UnlockedFile.ReadAllText(settings) + LinuxPostgresConf.Render(port), settingsMode);
            new ClusterMarker(installId, major, time.GetUtcNow()).Write(dataDir);
            Run(Chown, NoFollow, PostgresOwner, Path.Combine(dataDir, AtriumNames.ClusterMarkerFile));
            created = true;
            logger.LogInformation("Created cluster {Major}/{Name} on port {Port}.", major, AtriumNames.LinuxClusterName, port);
        }

        WriteAccessFiles([]);
        systemd.WriteUnit(
            AtriumNames.PostgresUnitName,
            SystemdUnits.PostgresService(unitDescription, BinDir(major), dataDir, Path.Combine(configDir, ConfFile)));
        systemd.Enable(AtriumNames.PostgresUnitName);
        return created;
    }

    public void WriteAccessFiles(IReadOnlyList<(string OsUser, string Role, string Database)> apps, string? restoreDatabase = null)
    {
        var configDir = ConfigDir(AtriumDefaults.PostgresMajor);
        var hba = LinuxHbaWriter.Render(
            apps.Select(app => new HbaEntry(app.Database, app.Role)).Concat(restoreDatabase is null ? [] : [new HbaEntry(restoreDatabase, AtriumNames.RestoreRole)]),
            PostgresOsUser,
            AtriumNames.BackupRole);
        var ident = PgIdentWriter.Render(
        [
            (PostgresOsUser, PostgresOsUser),
            ("root", PostgresOsUser),
            ("root", AtriumNames.BackupRole),
            .. restoreDatabase is null ? [] : new[] { ("root", AtriumNames.RestoreRole) },
            .. apps.Select(app => (app.OsUser, app.Role)),
        ]);
        WriteConfig(Path.Combine(configDir, Hba), hba, AccessFileMode);
        WriteConfig(Path.Combine(configDir, Ident), ident, AccessFileMode);
    }

    private void WriteConfig(string path, string content, UnixFileMode mode)
    {
        var partial = path + AtriumNames.PartialSuffix;
        File.Delete(partial);
        using (var stream = PrivateFile.CreateNew(partial))
        {
            stream.Write(Encoding.UTF8.GetBytes(content));
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(stream.SafeFileHandle, mode);
            }

            stream.Flush(flushToDisk: true);
        }

        Run(Chown, NoFollow, PostgresOwner, partial);
        File.Move(partial, path, overwrite: true);
    }

    private void Run(string file, params string[] arguments)
    {
        var result = runner.Run(file, arguments, CommandTimeout);
        if (result.ExitCode != 0)
        {
            throw new AtriumToolException(AtriumExitCode.Error, $"{file} failed with exit code {result.ExitCode}.");
        }
    }
}

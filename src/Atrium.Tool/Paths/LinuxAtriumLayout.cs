// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Globalization;
using System.Text.RegularExpressions;
using Atrium.Tool.Apps;
using Atrium.Tool.Constants;

namespace Atrium.Tool.Paths;

/// <summary>
/// Linux layout: the registry and the admin folder below <c>/etc/atrium</c> (root 0755, <c>admin</c> 0700), data below
/// <c>/var/lib/atrium</c>, the cluster at <c>/var/lib/postgresql/&lt;major&gt;/atrium</c> and the program below <c>/usr/lib/atrium</c>.
/// The roots are parameters so tests can use throwaway folders.
/// </summary>
/// <param name="configRoot">Absolute config root; production uses /etc/atrium.</param>
/// <param name="dataRoot">Absolute data root; production uses /var/lib/atrium.</param>
/// <param name="programRoot">Absolute program root; production uses /usr/lib/atrium.</param>
/// <param name="clusterRoot">Absolute folder that holds the PostgreSQL clusters; production uses /var/lib/postgresql.</param>
/// <param name="lockFile">Absolute path of the provisioning lock file; production uses /run/atrium.lock (only root can create files in /run).</param>
public sealed partial class LinuxAtriumLayout(string configRoot, string dataRoot, string programRoot, string clusterRoot, string lockFile) : AtriumLayout
{
    private const string BackupLockName = "atrium-backup.lock";
    private const string ModelsLockName = "atrium-models.lock";
    private const string ClusterFolder = "atrium";
    private const string ClusterBase = "/var/lib/postgresql";

    public static LinuxAtriumLayout Production() => new(
        AtriumPaths.LinuxConfigRoot, AtriumPaths.LinuxDataRoot, AtriumPaths.LinuxProgramRoot, ClusterBase, AtriumPaths.LinuxLockFile);

    public override string Root => configRoot;

    public override string Admin => Path.Combine(configRoot, AtriumPaths.AdminFolder);

    public override string Logs => Path.Combine(dataRoot, AtriumPaths.LogsFolder);

    public override string SttModels => Path.Combine(dataRoot, AtriumPaths.SttModelsFolder);

    public override string Speech => Path.Combine(dataRoot, AtriumPaths.SpeechFolder);

    public override string RegistryFile => Path.Combine(configRoot, AtriumNames.RegistryFile);

    public override string LockFile => lockFile;

    public override string ModelsLockFile => Path.Combine(Path.GetDirectoryName(lockFile)!, ModelsLockName);

    public override string BackupLockFile => Path.Combine(Path.GetDirectoryName(lockFile)!, BackupLockName);

    public override string BackupsRoot => Path.Combine(dataRoot, AtriumPaths.BackupsFolder);

    public override string PgDataRoot => clusterRoot;

    public override string ProgramBase => programRoot;

    public override string VersionsRoot => Path.Combine(programRoot, AtriumPaths.VersionsFolder);

    public override string PgData(int major) => Path.Combine(clusterRoot, major.ToString(CultureInfo.InvariantCulture), ClusterFolder);

    public override string Backups(AppId app) => Path.Combine(BackupsRoot, app.Value);

    public override string ProgramRoot(string atriumVersion) =>
        Version().IsMatch(atriumVersion)
            ? Path.Combine(VersionsRoot, atriumVersion)
            : throw new ArgumentException($"'{atriumVersion}' is not a valid atriumVersion.", nameof(atriumVersion));

    [GeneratedRegex(@"^[0-9]+\.[0-9]+\.[0-9]+\z")]
    private static partial Regex Version();
}

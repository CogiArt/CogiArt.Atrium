// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Apps;
using Atrium.Tool.Constants;
using Atrium.Tool.Paths;

namespace Atrium.Tool.Platform.Docker;

/// <summary>
/// Docker layout: the registry in the registry volume (apps mount it read-only), the admin files and the lock files in their own
/// volume that only the provisioning job mounts (an app that can open a lock file can hold it, even read-only), backups and speech data below the data volume. The cluster and the program are not ours here
/// (the PostgreSQL container owns its data).
/// </summary>
/// <param name="registryRoot">Registry volume mount.</param>
/// <param name="adminRoot">Admin volume mount.</param>
/// <param name="dataRoot">Data volume mount.</param>
public sealed class DockerAtriumLayout(string registryRoot, string adminRoot, string dataRoot) : AtriumLayout
{
    private const string BackupLockName = "atrium-backup.lock";
    private const string ModelsLockName = "atrium-models.lock";
    private const string NotUsed = "/dev/null";

    public static DockerAtriumLayout Production() => new(DockerSettings.RegistryRoot, DockerSettings.AdminRoot, DockerSettings.DataRoot);

    public override string Root => registryRoot;

    public override string Admin => adminRoot;

    public string Data => dataRoot;

    public override string Logs => Path.Combine(dataRoot, AtriumPaths.LogsFolder);

    public override string SttModels => Path.Combine(dataRoot, AtriumPaths.SttModelsFolder);

    public override string Speech => Path.Combine(dataRoot, AtriumPaths.SpeechFolder);

    public override string RegistryFile => Path.Combine(registryRoot, AtriumNames.RegistryFile);

    public override string LockFile => Path.Combine(adminRoot, DockerSettings.LockFileName);

    public override string ModelsLockFile => Path.Combine(adminRoot, ModelsLockName);

    public override string BackupLockFile => Path.Combine(adminRoot, BackupLockName);

    public override string BackupsRoot => Path.Combine(dataRoot, AtriumPaths.BackupsFolder);

    public override string PgDataRoot => NotUsed;

    public override string ProgramBase => NotUsed;

    public override string VersionsRoot => NotUsed;

    public override string PgData(int major) => NotUsed;

    public override string Backups(AppId app) => Path.Combine(BackupsRoot, app.Value);

    public override string ProgramRoot(string atriumVersion) => NotUsed;
}

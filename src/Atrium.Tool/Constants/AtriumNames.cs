// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

namespace Atrium.Tool.Constants;

/// <summary>
/// Technical names of Atrium that never change: services and units, scheduled task, synchronisation objects, database roles,
/// registry and marker files, the uninstall entry, the key helper URL scheme and the speech models every setup installs.
/// </summary>
public static class AtriumNames
{
    public const string ProductName = "Atrium";
    public const string Publisher = "Heribert Gasparoli";
    public const string AuditusAppId = "auditus";
    public const string WindowsX64Rid = "win-x64";
    public const string WindowsArm64Rid = "win-arm64";
    public const string NetworkServiceAccount = "NT AUTHORITY\\NetworkService";
    public const string PostgresService = "AtriumPostgres";
    public const string SpeechService = "AtriumSpeech";
    public const string PostgresUnit = "atrium-postgres";
    public const string PostgresUnitName = "atrium-postgres.service";
    public const string SpeechUnit = "atrium-speech";
    public const string SpeechUser = "atrium-speech";
    public const string BackupUnit = "atrium-backup";
    public const string BackupTimer = "atrium-backup.timer";
    public const string BackupService = "atrium-backup.service";
    public const string RestorePathUnitTemplate = "atrium-restore@{0}.path";
    public const string ProvisionJob = "atrium-provision";
    public const string RestoreJob = "atrium-restore";
    public const string LinuxClusterName = "atrium";
    public const string ProvisioningMutex = "Global\\Atrium.Provisioning";
    public const string NightlyTask = @"\Atrium\Nightly backup";
    public const string BackupMutex = "Global\\Atrium.Backup";
    public const string ModelsMutex = "Global\\Atrium.Models";
    public const string KeyHelperMutex = "Global\\Atrium.KeyHelper";
    public const string NightlyTaskPath = "\\Atrium\\";
    public const string NightlyTaskName = "Nightly backup";
    public const string EventSource = "Atrium";
    public const string AdminRole = "atrium_admin";
    public const string BackupRole = "atrium_backup";
    public const string RestoreRole = "atrium_restore";
    public const string SignInIdentifier = "atrium_signin";
    public const string SignInRegistryKey = "signIn";
    public const string ReadAllDataRole = "pg_read_all_data";
    public const string ArpKey = "Atrium";
    public const string UrlScheme = "atrium-keyhelper";
    public const string ToolExecutable = "atrium";
    public const string KeyHelperExecutable = "atrium-keyhelper";
    public const string ClusterMarkerFile = "atrium-cluster.json";
    public const string RegistryFile = "atrium.json";
    public const string RegistryPartialFile = "atrium.json.partial";
    public const string RegistryBackupFile = "atrium.json.bak";
    public const string BackupIndexFile = "index.json";
    public const string BackupFileExtension = ".atrbak";
    public const string PartialSuffix = ".partial";
    public const string ParakeetModel = "parakeet-tdt-0.6b-v3-int8";
    public const string RibbonModel = "ribbon-1-int8";
    public const string SupertonicModel = "supertonic-3-int8";
}

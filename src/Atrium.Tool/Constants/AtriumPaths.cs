// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

namespace Atrium.Tool.Constants;

/// <summary>
/// Folder and file names of the Atrium layout on Windows (below ProgramData and Program Files) and the fixed Linux paths.
/// </summary>
public static class AtriumPaths
{
    public const string RootFolder = "Atrium";
    public const string VersionsFolder = "versions";
    public const string AdminFolder = "admin";
    public const string PgDataFolder = "pgdata";
    public const string SttModelsFolder = "stt-models";
    public const string BackupsFolder = "backups";
    public const string AppKeyExtension = ".key";
    public const string AppMadeFolder = "app-made";
    public const string LogsFolder = "logs";
    public const string AppKeysFolder = "app-keys";
    public const string BackupKeyringFolder = "backup-keyring";
    public const string PgSuperuserFile = "pg-superuser";
    public const string PgBackupFile = "pg-backup";
    public const string SpeechFolder = "speech";
    public const string SpeechAdminTokenFile = "admin-token";
    public const string SpeechClientsFile = "clients";
    public const string LockFile = "atrium.lock";
    public const string ModelsLockFile = "atrium-models.lock";
    public const string BackupLockFile = "atrium-backup.lock";
    public const string MachineKeysFolder = "machine-keys";
    public const string PayloadToolFolder = "tool";
    public const string PayloadToolExecutable = "atrium.exe";
    public const string PayloadKeyHelperFolder = "keyhelper";
    public const string PayloadKeyHelperExecutable = "atrium-keyhelper.exe";
    public const string PayloadPgsqlFolder = "pgsql";
    public const string PayloadBinFolder = "bin";
    public const string PgCtlExecutable = "pg_ctl.exe";
    public const string StagingPrefix = ".staging-";
    public const string AsidePrefix = ".old-";
    public const string LogFilePrefix = "atrium-";
    public const string LogFileExtension = ".log";
    public const string LinuxConfigRoot = "/etc/atrium";
    public const string LinuxAdminRoot = "/etc/atrium/admin";
    public const string LinuxDataRoot = "/var/lib/atrium";
    public const string LinuxProgramRoot = "/usr/lib/atrium";
    public const string LinuxToolLink = "/usr/local/sbin/atrium";
    public const string LinuxLockFile = "/run/lock/atrium.lock";
}

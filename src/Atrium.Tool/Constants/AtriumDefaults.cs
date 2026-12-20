// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

namespace Atrium.Tool.Constants;

/// <summary>
/// Fixed numbers and versions of the Atrium design: ports and search widths, lock wait, backup schedule and retention, Stt idle
/// unload, registry schema version, PostgreSQL major and the sizes of generated secrets.
/// </summary>
public static class AtriumDefaults
{
    public const int PostgresFirstPort = 5580;
    public const int PostgresPortSearchWidth = 50;
    public const int SpeechFirstPort = 5575;
    public const int SpeechPortSearchWidth = 5;
    public const int SignInReservedPort = 5574;
    public const int LockWaitMinutes = 10;
    public const int ModelsLockWaitMinutes = 90;
    public const int BackupLockWaitMinutes = 240;
    public const int DumpTimeoutHours = 6;
    public const int TaskCommandSeconds = 60;
    public const int ToolVersionTimeoutSeconds = 10;
    public const int SnapshotConnectSeconds = 10;
    public const int RecentProtectedHours = 24;
    public const int MaxKeyringFiles = 5000;
    public const int MaxKeyringDepth = 32;
    public const int CopyBufferBytes = 81920;
    public const long MaxKeyringBytes = 256L * 1024 * 1024;
    public const int ModelInstallTimeoutMinutes = 60;
    public const int ModelProgressSeconds = 30;
    public const int ServiceTimeoutMinutes = 2;
    public const int BackupRetentionDays = 14;
    public const int NightlyStaleHours = 26;
    public const int NightlyHour = 2;
    public const int NightlyMinute = 30;
    public const int NightlyJitterMinutes = 20;
    public const int SttIdleUnloadSeconds = 300;
    public const int SpeechHealthTimeoutSeconds = 60;
    public const int SpeechHealthIntervalMilliseconds = 500;
    public const int SpeechProbeTimeoutSeconds = 5;
    public const int RegistrySchemaVersion = 1;
    public const int PostgresMajor = 19;
    public const string SttFloorVersion = "1.3.0";
    public const string SttPayloadFolder = "stt";
    public const string LoopbackAddress = "127.0.0.1";
    public const int PasswordBytes = 32;
    public const int AppKeyBytes = 32;
    public const string UnknownVersion = "0.0.0";
    public const string SttVersionFile = "stt-version.txt";
}

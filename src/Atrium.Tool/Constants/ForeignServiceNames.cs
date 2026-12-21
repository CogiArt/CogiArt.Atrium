// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

namespace Atrium.Tool.Constants;

/// <summary>
/// Services and folders of other products that Atrium must never stop, change, reuse or delete; the legacy Auditus names also feed
/// the old-structure detector. The only source file allowed to spell these names.
/// </summary>
public static class ForeignServiceNames
{
    public const string Postgres = "KlacksPostgres";
    public const string Speech = "KlacksStt";
    public const string AuditusPostgres = "CogiArtAuditusPostgres";
    public const string AuditusSpeech = "CogiArtAuditusStt";
    public const string AuditusPrefix = "CogiArtAuditus";
    public const string DictorPrefix = "CogiArtDictor";
    public const string SpeechExecutable = "Klacks.Stt.exe";
    public const string SpeechLinuxExecutable = "Klacks.Stt";
    public const string AuditusDataFolder = "CogiArtAuditus";
    public const string LinuxAuditusConfigRoot = "/etc/auditus";
}

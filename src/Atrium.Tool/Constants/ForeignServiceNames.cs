// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

namespace Atrium.Tool.Constants;

/// <summary>
/// Services and folders of other products that Atrium must never stop, change, reuse or delete; the legacy Distill names also feed
/// the old-structure detector. The only source file allowed to spell these names.
/// </summary>
public static class ForeignServiceNames
{
    public const string Postgres = "KlacksPostgres";
    public const string Speech = "KlacksStt";
    public const string DistillPostgres = "KlacksDistillPostgres";
    public const string DistillSpeech = "KlacksDistillStt";
    public const string DistillPrefix = "KlacksDistill";
    public const string PenninoPrefix = "KlacksPennino";
    public const string SpeechExecutable = "Klacks.Stt.exe";
    public const string SpeechLinuxExecutable = "Klacks.Stt";
    public const string DistillDataFolder = "KlacksDistill";
    public const string LinuxDistillConfigRoot = "/etc/distill";
}

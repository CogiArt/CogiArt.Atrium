// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

namespace Atrium.Tool.Apps;

/// <summary>
/// Names of the values Atrium writes into an app's secrets (key-per-file file names on Windows, variable names in the Linux env file);
/// a double underscore is the configuration section separator of .NET.
/// </summary>
public static class SecretNames
{
    public const string ConnectionString = "ConnectionStrings__Default";
    public const string SpeechApiKey = "Speech__ApiKey";
    public const string SpeechLocalSttUrl = "Speech__LocalSttUrl";
    public const string BackupKey = "Atrium__BackupKey";
    public const string RegistryPath = "Atrium__RegistryPath";

    public static IReadOnlyList<string> All { get; } = [ConnectionString, SpeechApiKey, SpeechLocalSttUrl, BackupKey, RegistryPath];
}

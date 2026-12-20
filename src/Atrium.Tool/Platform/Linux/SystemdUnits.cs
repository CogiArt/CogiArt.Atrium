// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Globalization;
using System.Text;
using Atrium.Tool.Constants;

namespace Atrium.Tool.Platform.Linux;

/// <summary>
/// The text of the systemd units Atrium installs on Linux: its own PostgreSQL cluster (not the distribution's <c>postgresql@</c>
/// unit, which stays untouched), the speech service, and the nightly backup service with its timer. The description line carries the
/// display name in the install language; the units never contain a secret (the speech unit reads its keys from a root-only file).
/// </summary>
public static class SystemdUnits
{
    public const string PostgresDescription = "Atrium Database";
    public const string PostgresUser = "postgres";
    public const string BackupCalendar = "*-*-* 02:10:00";
    public const string BackupRandomDelay = "40min";
    public const string SpeechEnvironmentFile = "speech.env";
    private const string Line = "\n";

    public static string PostgresService(string description, string binDir, string dataDir, string configFile) =>
        Join(
            "[Unit]",
            $"Description={Clean(description)}",
            "After=network.target",
            string.Empty,
            "[Service]",
            "Type=notify",
            $"User={PostgresUser}",
            $"ExecStart={Quote(Slash(binDir, "postgres"))} -D {Quote(dataDir)} -c config_file={Quote(configFile)}",
            "ExecReload=/bin/kill -HUP $MAINPID",
            "KillMode=mixed",
            "KillSignal=SIGINT",
            "TimeoutSec=120",
            "Restart=on-failure",
            "OOMScoreAdjust=-900",
            string.Empty,
            "[Install]",
            "WantedBy=multi-user.target");

    public static string SpeechService(string description, string sttExecutable, string adminFolder, string workingDirectory) =>
        Join(
            "[Unit]",
            $"Description={Clean(description)}",
            $"After=network.target {AtriumNames.PostgresUnitName}",
            string.Empty,
            "[Service]",
            $"User={AtriumNames.SpeechUser}",
            $"WorkingDirectory={Quote(workingDirectory).Trim('"')}",
            $"EnvironmentFile={Quote(Slash(adminFolder, SpeechEnvironmentFile)).Trim('"')}",
            $"ExecStart={Quote(sttExecutable)}",
            "Restart=on-failure",
            "NoNewPrivileges=true",
            "ProtectSystem=strict",
            "ProtectHome=true",
            "PrivateTmp=true",
            $"ReadWritePaths={Quote(workingDirectory)}",
            string.Empty,
            "[Install]",
            "WantedBy=multi-user.target");

    public static string BackupService(string description, string toolPath) =>
        Join(
            "[Unit]",
            $"Description={Clean(description)}",
            $"After={AtriumNames.PostgresUnitName}",
            string.Empty,
            "[Service]",
            "Type=oneshot",
            "NoNewPrivileges=true",
            "ProtectHome=true",
            "PrivateTmp=true",
            $"ExecStart={Quote(toolPath)} backup --all --reason nightly");

    public static string BackupTimer(string description) =>
        Join(
            "[Unit]",
            $"Description={Clean(description)}",
            string.Empty,
            "[Timer]",
            $"OnCalendar={BackupCalendar}",
            $"RandomizedDelaySec={BackupRandomDelay}",
            "Persistent=true",
            string.Empty,
            "[Install]",
            "WantedBy=timers.target");

    private static string Join(params string[] lines)
    {
        var text = new StringBuilder();
        foreach (var line in lines)
        {
            text.Append(line).Append(Line);
        }

        return text.ToString();
    }

    private static string Slash(string folder, string name) => folder.TrimEnd('/') + "/" + name;

    private static string Clean(string value) => value.ReplaceLineEndings(" ").Trim();

    private static string Quote(string value)
    {
        if (value.Contains('"', StringComparison.Ordinal) || value.Contains('\n', StringComparison.Ordinal) || value.Contains('%', StringComparison.Ordinal))
        {
            throw new ArgumentException(string.Create(CultureInfo.InvariantCulture, $"'{value}' cannot be written into a unit file."), nameof(value));
        }

        return $"\"{value}\"";
    }
}

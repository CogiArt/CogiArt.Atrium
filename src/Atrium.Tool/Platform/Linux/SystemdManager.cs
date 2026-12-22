// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Text;
using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Paths;
using Atrium.Tool.Processes;

namespace Atrium.Tool.Platform.Linux;

/// <summary>
/// Manages Atrium's own systemd units through <c>systemctl</c>. Only unit names that start with <c>atrium-</c> and end in a known unit
/// suffix are accepted, so no other unit of the machine can be written, started, stopped or removed through it. Unit files are written
/// root-owned 0644 below the unit folder through a temporary file and a rename.
/// </summary>
/// <param name="runner">Runs systemctl.</param>
/// <param name="unitFolder">Folder of the unit files; production uses /etc/systemd/system.</param>
public sealed class SystemdManager(IProcessRunner runner, string unitFolder) : ISystemd
{
    public const string ProductionUnitFolder = "/etc/systemd/system";
    private const string Systemctl = "systemctl";
    private const string Prefix = "atrium-";
    private const string TemporarySuffix = ".partial";
    private const int ExitInactive = 3;
    private static readonly string[] Suffixes = [".service", ".timer"];
    private static readonly UTF8Encoding Utf8WithoutBom = new(encoderShouldEmitUTF8Identifier: false);
    private static readonly TimeSpan Timeout = TimeSpan.FromMinutes(2);
    private static readonly UnixFileMode UnitMode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.GroupRead | UnixFileMode.OtherRead;

    public bool UnitExists(string unit) => File.Exists(PathOf(unit));

    public void WriteUnit(string unit, string content)
    {
        var path = PathOf(unit);
        Directory.CreateDirectory(unitFolder);
        var partial = path + TemporarySuffix;
        File.Delete(partial);
        using (var stream = PrivateFile.CreateNew(partial))
        {
            stream.Write(Utf8WithoutBom.GetBytes(content));
            if (!OperatingSystem.IsWindows())
            {
                File.SetUnixFileMode(stream.SafeFileHandle, UnitMode);
            }
        }

        File.Move(partial, path, overwrite: true);
        Run("daemon-reload");
    }

    public void Enable(string unit) => Run("enable", Checked(unit));

    public void Start(string unit) => Run("start", Checked(unit));

    public void Stop(string unit) => Run("stop", Checked(unit));

    public bool IsActive(string unit)
    {
        var name = Checked(unit);
        try
        {
            return runner.Run(Systemctl, ["is-active", "--quiet", name], Timeout).ExitCode == 0;
        }
        catch (AtriumToolException)
        {
            return false;
        }
    }

    public void RemoveUnit(string unit)
    {
        var path = PathOf(unit);
        runner.Run(Systemctl, ["disable", "--now", Checked(unit)], Timeout);
        File.Delete(path);
        Run("daemon-reload");
    }

    private string PathOf(string unit) => Path.Combine(unitFolder, Checked(unit));

    private static string Checked(string unit)
    {
        var plain = unit.IndexOfAny(['/', '\\', ' ', '\n']) < 0 && !unit.Contains("..", StringComparison.Ordinal);
        return plain && unit.StartsWith(Prefix, StringComparison.Ordinal) && Suffixes.Any(suffix => unit.EndsWith(suffix, StringComparison.Ordinal))
            ? unit
            : throw new AtriumToolException(AtriumExitCode.Error, $"'{unit}' is not an Atrium unit name; nothing was changed.");
    }

    private void Run(params string[] arguments)
    {
        var result = runner.Run(Systemctl, arguments, Timeout);
        if (result.ExitCode != 0 && result.ExitCode != ExitInactive)
        {
            throw new AtriumToolException(AtriumExitCode.Error, $"systemctl {arguments[0]} failed with exit code {result.ExitCode}.");
        }
    }
}

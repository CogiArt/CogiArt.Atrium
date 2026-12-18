// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Text.RegularExpressions;
using Atrium.Tool.Constants;

namespace Atrium.Tool.Paths;

/// <summary>
/// Windows layout: data below C:\ProgramData\Atrium, program files below C:\Program Files\Atrium\versions\&lt;v&gt;, and the
/// protected access lists of the data root (Users may read atrium.json) and of the admin folder (SYSTEM and Administrators only).
/// </summary>
/// <param name="dataRoot">Absolute data root; production uses ProgramData\Atrium, CI a throwaway folder of the run.</param>
/// <param name="programFilesRoot">Absolute program root; production uses Program Files\Atrium.</param>
public sealed partial class WindowsAtriumLayout : AtriumLayout
{
    public static readonly AclSpec RootAcl = new(
        [WellKnownSids.LocalSystem, WellKnownSids.Administrators], [], [WellKnownSids.Users], WellKnownSids.Administrators);

    public static readonly AclSpec AdminAcl = new(
        [WellKnownSids.LocalSystem, WellKnownSids.Administrators], [], [], WellKnownSids.Administrators);

    private readonly string _data;
    private readonly string _program;

    public WindowsAtriumLayout(string dataRoot, string programFilesRoot)
    {
        if (!Path.IsPathFullyQualified(dataRoot) || !Path.IsPathFullyQualified(programFilesRoot))
        {
            throw new ArgumentException("The Atrium roots must be absolute paths.");
        }

        _data = Path.GetFullPath(dataRoot);
        _program = Path.GetFullPath(programFilesRoot);
    }

    public override string Root => _data;

    public override string Admin => Path.Combine(_data, AtriumPaths.AdminFolder);

    public override string Logs => Path.Combine(_data, AtriumPaths.LogsFolder);

    public override string SttModels => Path.Combine(_data, AtriumPaths.SttModelsFolder);

    public override string RegistryFile => Path.Combine(_data, AtriumNames.RegistryFile);

    public override string LockFile => Path.Combine(_data, AtriumPaths.LockFile);

    public override string BackupsRoot => Path.Combine(_data, AtriumPaths.BackupsFolder);

    public static WindowsAtriumLayout Production() => new(
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), AtriumPaths.RootFolder),
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), AtriumPaths.RootFolder));

    public override string PgData(int major) =>
        Path.Combine(_data, AtriumPaths.PgDataFolder, major.ToString(System.Globalization.CultureInfo.InvariantCulture));

    public override string Backups(string appId) => Path.Combine(BackupsRoot, Checked(appId, Identifier(), nameof(appId)));

    public override string ProgramRoot(string atriumVersion) =>
        Path.Combine(_program, AtriumPaths.VersionsFolder, Checked(atriumVersion, Version(), nameof(atriumVersion)));

    private static string Checked(string value, Regex rule, string name) =>
        rule.IsMatch(value) ? value : throw new ArgumentException($"'{value}' is not a valid {name}.", name);

    [GeneratedRegex(@"^[0-9]+\.[0-9]+\.[0-9]+\z")]
    private static partial Regex Version();

    [GeneratedRegex(@"^[a-z][a-z0-9_]{1,29}\z")]
    private static partial Regex Identifier();
}

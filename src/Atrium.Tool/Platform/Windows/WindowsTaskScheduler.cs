// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Runtime.Versioning;
using System.Text;
using Atrium.Tool.Constants;
using Atrium.Tool.Processes;

namespace Atrium.Tool.Platform.Windows;

/// <summary>
/// Creates or replaces the task \Atrium\Nightly backup through schtasks.exe from an XML definition (written to a temporary file in the
/// admin folder, UTF-16 as schtasks expects), and deletes it again. Deleting a task that does not exist is not an error.
/// </summary>
/// <param name="runner">Runs schtasks.exe.</param>
/// <param name="workFolder">Admin-only folder for the temporary definition file.</param>
[SupportedOSPlatform("windows")]
public sealed class WindowsTaskScheduler(IProcessRunner runner, string workFolder) : ITaskScheduler
{
    private const string Tool = "schtasks.exe";
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(AtriumDefaults.TaskCommandSeconds);

    public void EnsureNightlyBackup(string toolPath)
    {
        Directory.CreateDirectory(workFolder);
        var definition = Path.Combine(workFolder, Guid.NewGuid().ToString("N") + ".task.xml");
        try
        {
            File.WriteAllText(definition, NightlyTaskXml.Build(toolPath), Encoding.Unicode);
            runner.Run(Tool, ["/Create", "/TN", AtriumNames.NightlyTask, "/XML", definition, "/F"], Timeout);
        }
        finally
        {
            File.Delete(definition);
        }
    }

    public void RemoveNightlyBackup()
    {
        var query = runner.Run(Tool, ["/Query", "/FO", "LIST"], Timeout);
        if (query.Output.Contains(AtriumNames.NightlyTask, StringComparison.OrdinalIgnoreCase))
        {
            runner.Run(Tool, ["/Delete", "/TN", AtriumNames.NightlyTask, "/F"], Timeout);
        }
    }
}

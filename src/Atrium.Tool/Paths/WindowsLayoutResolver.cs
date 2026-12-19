// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Runtime.Versioning;

namespace Atrium.Tool.Paths;

/// <summary>
/// The layout the commands use: ProgramData and Program Files, except that a Debug build honours ATRIUM_IT_ROOT, the throwaway data
/// root of the elevated CI tests (program files then go to &lt;root&gt;-program), when ATRIUM_IT=1 and GITHUB_ACTIONS=true are set too.
/// Release builds never read the variables; Debug payloads are for CI only.
/// </summary>
[SupportedOSPlatform("windows")]
public static class WindowsLayoutResolver
{
    private const string TestRootVariable = "ATRIUM_IT_ROOT";
    private const string TestProgramSuffix = "-program";
    private const string OptInVariable = "ATRIUM_IT";
    private const string RunnerVariable = "GITHUB_ACTIONS";
    private const string Enabled = "1";
    private const string True = "true";

    public static bool IsCiTestRoot()
    {
#if DEBUG
        return !string.IsNullOrEmpty(Environment.GetEnvironmentVariable(TestRootVariable))
            && Environment.GetEnvironmentVariable(OptInVariable) == Enabled
            && string.Equals(Environment.GetEnvironmentVariable(RunnerVariable), True, StringComparison.OrdinalIgnoreCase);
#else
        return false;
#endif
    }

    public static WindowsAtriumLayout Current()
    {
#if DEBUG
        var testRoot = Environment.GetEnvironmentVariable(TestRootVariable);
        if (!string.IsNullOrEmpty(testRoot)
            && Environment.GetEnvironmentVariable(OptInVariable) == Enabled
            && string.Equals(Environment.GetEnvironmentVariable(RunnerVariable), True, StringComparison.OrdinalIgnoreCase))
        {
            return new WindowsAtriumLayout(testRoot, testRoot + TestProgramSuffix);
        }
#endif
        return WindowsAtriumLayout.Production();
    }
}

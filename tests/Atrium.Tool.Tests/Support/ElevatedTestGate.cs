// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Security.Principal;

namespace Atrium.Tool.Tests.Support;

/// <summary>
/// Gate of every test in the Elevated category: it runs only on a disposable CI runner (GITHUB_ACTIONS=true), with ATRIUM_IT=1 and,
/// on Windows, in an elevated process; everywhere else the test is ignored before it can create a service, a firewall rule or a
/// machine-wide folder. ATRIUM_IT_ROOT names the throwaway data root the CI job created for the run.
/// </summary>
public static class ElevatedTestGate
{
    public const string Category = "Elevated";

    private const string OptInVariable = "ATRIUM_IT";
    private const string RunnerVariable = "GITHUB_ACTIONS";
    private const string RootVariable = "ATRIUM_IT_ROOT";
    private const string Enabled = "1";
    private const string True = "true";

    public static string Root { get; private set; } = string.Empty;

    public static void Require()
    {
        if (Environment.GetEnvironmentVariable(OptInVariable) != Enabled
            || !string.Equals(Environment.GetEnvironmentVariable(RunnerVariable), True, StringComparison.OrdinalIgnoreCase))
        {
            Assert.Ignore("Elevated tests run only on a disposable CI runner with ATRIUM_IT=1.");
        }

        if (OperatingSystem.IsWindows() && !new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator))
        {
            Assert.Ignore("Elevated tests need an elevated process.");
        }

        var root = Environment.GetEnvironmentVariable(RootVariable);
        if (string.IsNullOrWhiteSpace(root))
        {
            Assert.Fail("ATRIUM_IT_ROOT must name the throwaway data root of this CI run.");
        }

        Root = root!;
    }
}

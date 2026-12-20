// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Reflection;
using System.Runtime.Versioning;
using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Ensure;
using Atrium.Tool.Legacy;
using Atrium.Tool.Locking;
using Atrium.Tool.Logging;
using Atrium.Tool.Ports;
using Atrium.Tool.Registry;
using Atrium.Tool.Speech;
using Microsoft.Extensions.Logging;

namespace Atrium.Tool.Platform.Linux;

/// <summary>
/// Runs <c>atrium ensure</c> on Debian/Ubuntu: refuses to run unless root, builds the Linux services on the real system and runs them.
/// </summary>
[UnsupportedOSPlatform("windows")]
public static class LinuxEnsureComposition
{
    private const string VersionSeparator = "+";
    private const string FallbackVersion = AtriumDefaults.UnknownVersion;

    public static int Run(EnsureOptions options, SecretRedactor redactor, TextWriter error)
    {
        LegacyDistillGuard.Refuse(options, new LegacyDistillDetector(_ => false, string.Empty));
        using var host = LinuxHost.Open("atrium ensure", redactor, error);
        new LinuxEnsureService(
            host.Layout,
            ToolVersion(),
            host.Provisioner,
            host.Systemd,
            port => new SocketPostgresAdmin(port),
            new LinuxProvisioningLock(host.Layout.LockFile),
            new RegistryStore(host.Layout.Root, host.Factory.CreateLogger<RegistryStore>()),
            new TcpPortProbe(),
            Path.Combine(host.Layout.ProgramBase, AtriumNames.ToolExecutable),
            host.Factory.CreateLogger<LinuxEnsureService>(),
            new LinuxSpeechProvisioner(
                host.Layout, host.Systemd, host.Runner, new TcpPortProbe(), new HttpSpeechProbe(), host.Redactor, host.Factory.CreateLogger<LinuxSpeechProvisioner>())).RunAsync(CancellationToken.None).GetAwaiter().GetResult();
        return (int)AtriumExitCode.Ok;
    }

    private static string ToolVersion()
    {
        var text = typeof(LinuxEnsureComposition).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion ?? FallbackVersion;
        return text.Split(VersionSeparator)[0];
    }
}

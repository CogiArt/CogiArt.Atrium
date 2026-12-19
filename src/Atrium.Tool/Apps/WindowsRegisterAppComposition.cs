// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Runtime.Versioning;
using Atrium.Tool.Constants;
using Atrium.Tool.Locking;
using Atrium.Tool.Logging;
using Atrium.Tool.Paths;
using Atrium.Tool.Platform.Windows;
using Atrium.Tool.Postgres;
using Atrium.Tool.Registry;
using Atrium.Tool.Speech;
using Microsoft.Extensions.Logging;

namespace Atrium.Tool.Apps;

/// <summary>
/// Builds the real register-app on Windows and runs it with an administrator check first (exit 1 without elevation). A failure is
/// also written to the dated log file before it reaches the entry point, which reports it on standard error.
/// </summary>
[SupportedOSPlatform("windows")]
public static class WindowsRegisterAppComposition
{
    private const string CommandName = "atrium register-app";

    /// <param name="options">Parsed command line.</param>
    /// <param name="redactor">Shared redactor of this run.</param>
    /// <param name="error">Standard error.</param>
    public static int Run(RegisterAppOptions options, SecretRedactor redactor, TextWriter error)
    {
        Elevation.Require(CommandName);

        var layout = WindowsLayoutResolver.Current();
        using var log = new AtriumLog(redactor, [new TextWriterLogSink(error), new FileLogSink(layout.Logs)], TimeProvider.System);
        var factory = new AtriumLoggerFactory(log);
        var acl = new WindowsAclWriter();
        var service = new RegisterAppService(
            layout,
            new WindowsProvisioningLock(WindowsLockProbe.MutexName, layout.LockFile),
            new RegistryStore(layout.Root, factory.CreateLogger<RegistryStore>()),
            (port, password) => new NpgsqlPostgresAdmin(port, password),
            new WindowsKeyPerFileSecretsWriter(layout, acl),
            new AppKeyStore(layout, new DpapiMachineProtector(), acl),
            acl,
            ServiceAccountSid.Resolve,
            redactor,
            TimeProvider.System,
            factory.CreateLogger<RegisterAppService>());
        try
        {
            service.RunAsync(options, CancellationToken.None).GetAwaiter().GetResult();
            if (options.Models is { Count: > 0 } models && !options.NoModelDownload)
            {
                WindowsSpeechModels.Installer(layout, factory, redactor).EnsureInstalledAsync(models, CancellationToken.None).GetAwaiter().GetResult();
            }
        }
        catch (Exception failure)
        {
            using var fileOnly = new AtriumLog(redactor, [new FileLogSink(layout.Logs)], TimeProvider.System);
            fileOnly.CreateLogger(typeof(RegisterAppService).FullName!).LogError(failure, "atrium register-app failed: {Message}", failure.Message);
            throw;
        }

        return (int)AtriumExitCode.Ok;
    }
}

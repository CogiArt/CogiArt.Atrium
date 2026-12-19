// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Runtime.Versioning;
using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Locking;
using Atrium.Tool.Logging;
using Atrium.Tool.Paths;
using Atrium.Tool.Platform.Windows;
using Atrium.Tool.Registry;
using Atrium.Tool.Speech;
using Microsoft.Extensions.Logging;

namespace Atrium.Tool.Apps;

/// <summary>
/// Runs <c>atrium models add|remove</c> on Windows with an administrator check first: the need is recorded under the provisioning lock,
/// then the model is installed (add) or deleted when no app needs it (remove), each under the models lock after that lock is released.
/// </summary>
[SupportedOSPlatform("windows")]
public static class WindowsModelsComposition
{
    private const string CommandName = "atrium models";

    /// <param name="options">Parsed command line.</param>
    /// <param name="redactor">Shared redactor of this run.</param>
    /// <param name="error">Standard error.</param>
    public static int Run(ModelsOptions options, SecretRedactor redactor, TextWriter error)
    {
        Elevation.Require(CommandName);

        var layout = WindowsLayoutResolver.Current();
        using var log = new AtriumLog(redactor, [new TextWriterLogSink(error), new FileLogSink(layout.Logs)], TimeProvider.System);
        var factory = new AtriumLoggerFactory(log);
        var needs = new ModelNeedsService(
            new WindowsProvisioningLock(WindowsLockProbe.MutexName, layout.LockFile),
            new RegistryStore(layout.Root, factory.CreateLogger<RegistryStore>()),
            factory.CreateLogger<ModelNeedsService>());
        try
        {
            if (options.Add)
            {
                needs.Add(options.App, options.Model);
                if (!options.NoDownload)
                {
                    WindowsSpeechModels.Installer(layout, factory, redactor)
                        .EnsureInstalledAsync([options.Model], CancellationToken.None).GetAwaiter().GetResult();
                }
            }
            else
            {
                needs.Remove(options.App, options.Model);
                WindowsSpeechModels.Remover(layout, factory).RemoveUnneeded([options.Model]);
            }
        }
        catch (Exception failure)
        {
            using var fileOnly = new AtriumLog(redactor, [new FileLogSink(layout.Logs)], TimeProvider.System);
            fileOnly.CreateLogger(typeof(ModelNeedsService).FullName!).LogError(failure, "atrium models failed: {Message}", failure.Message);
            throw;
        }

        return (int)AtriumExitCode.Ok;
    }
}

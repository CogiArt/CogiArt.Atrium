// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Apps;
using Atrium.Tool.KeyHelper;

namespace Atrium.KeyHelper;

/// <summary>
/// Entry point of atrium-keyhelper.exe. Command-line arguments and URL parameters are ignored; a second start while a window is open
/// ends at once.
/// </summary>
internal static class Program
{
    [STAThread]
    private static void Main(string[] arguments)
    {
        using var instance = SingleInstance.TryAcquire();
        if (instance is null)
        {
            return;
        }

        ApplicationConfiguration.Initialize();
        using var composition = new WindowsKeyHelperComposition();
        Application.Run(new KeyHelperForm(composition.Flow, KeyHelperLaunch.Start(arguments, composition.Flow)));
    }
}

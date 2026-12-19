// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Atrium.Tool.Platform.Windows;

/// <summary>
/// Tells whether the tool was started on its own (from "Installed apps" or Explorer, so its console window closes with it) and shows a
/// message box there. A process that shares its console with a shell, has a redirected standard stream, runs non-interactively or as
/// a service never shows a box, so an installer, a script or a test cannot hang on it.
/// </summary>
[SupportedOSPlatform("windows")]
public static class InteractiveNotice
{
    private const int OwnConsoleOnly = 1;
    private const int ProcessListProbeSize = 2;
    private const uint IconWarning = 0x30;
    private const uint SystemModal = 0x1000;
    private const string Caption = "Atrium";

    public static bool StartedOnItsOwn()
    {
        var processes = new uint[ProcessListProbeSize];
        return Environment.UserInteractive
            && !Console.IsInputRedirected
            && !Console.IsOutputRedirected
            && !Console.IsErrorRedirected
            && GetConsoleProcessList(processes, (uint)processes.Length) == OwnConsoleOnly;
    }

    public static void Show(string text)
    {
        if (StartedOnItsOwn())
        {
            MessageBox(IntPtr.Zero, text, Caption, IconWarning | SystemModal);
        }
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint GetConsoleProcessList(uint[] processList, uint processCount);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int MessageBox(IntPtr owner, string text, string caption, uint type);
}

// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Atrium.Tool.Platform.Windows;

/// <summary>
/// Reads and sets the mandatory integrity label of a file or folder. A High label with no-write-up (and optionally no-read-up),
/// inherited by everything below, keeps processes of medium integrity, such as the unelevated session of the installing user, from
/// writing (or reading) there even when an access rule would allow it.
/// </summary>
[SupportedOSPlatform("windows")]
public static class MandatoryLabel
{
    private const string HighNoWriteUp = "S:(ML;OICI;NW;;;HI)";
    private const string HighNoWriteUpNoReadUp = "S:(ML;OICI;NWNR;;;HI)";
    private const int SddlRevision = 1;
    private const int FileObject = 1;
    private const uint LabelSecurityInformation = 0x10;
    private const int NoError = 0;

    public static void SetHigh(string path, bool noReadUp)
    {
        if (!ConvertStringSecurityDescriptorToSecurityDescriptorW(noReadUp ? HighNoWriteUpNoReadUp : HighNoWriteUp, SddlRevision, out var descriptor, IntPtr.Zero))
        {
            throw new Win32Exception(Marshal.GetLastPInvokeError(), $"The label for '{path}' could not be built.");
        }

        try
        {
            if (!GetSecurityDescriptorSacl(descriptor, out _, out var sacl, out _))
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError(), $"The label for '{path}' could not be read back.");
            }

            var result = SetNamedSecurityInfoW(path, FileObject, LabelSecurityInformation, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, sacl);
            if (result != NoError)
            {
                throw new Win32Exception(result, $"The integrity label of '{path}' could not be set.");
            }
        }
        finally
        {
            LocalFree(descriptor);
        }
    }

    public static string Get(string path)
    {
        var result = GetNamedSecurityInfoW(path, FileObject, LabelSecurityInformation, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, out var descriptor);
        if (result != NoError)
        {
            throw new Win32Exception(result, $"The integrity label of '{path}' could not be read.");
        }

        try
        {
            if (!ConvertSecurityDescriptorToStringSecurityDescriptorW(descriptor, SddlRevision, LabelSecurityInformation, out var sddl, IntPtr.Zero))
            {
                throw new Win32Exception(Marshal.GetLastPInvokeError(), $"The integrity label of '{path}' could not be converted.");
            }

            try
            {
                return Marshal.PtrToStringUni(sddl) ?? string.Empty;
            }
            finally
            {
                LocalFree(sddl);
            }
        }
        finally
        {
            LocalFree(descriptor);
        }
    }

    [DllImport("advapi32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ConvertStringSecurityDescriptorToSecurityDescriptorW(string sddl, int revision, out IntPtr descriptor, IntPtr size);

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ConvertSecurityDescriptorToStringSecurityDescriptorW(IntPtr descriptor, int revision, uint information, out IntPtr sddl, IntPtr length);

    [DllImport("advapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetSecurityDescriptorSacl(IntPtr descriptor, [MarshalAs(UnmanagedType.Bool)] out bool present, out IntPtr sacl, [MarshalAs(UnmanagedType.Bool)] out bool defaulted);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
    private static extern int SetNamedSecurityInfoW(string name, int type, uint information, IntPtr owner, IntPtr group, IntPtr dacl, IntPtr sacl);

    [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetNamedSecurityInfoW(string name, int type, uint information, IntPtr owner, IntPtr group, IntPtr dacl, IntPtr sacl, out IntPtr descriptor);

    [DllImport("kernel32.dll")]
    private static extern IntPtr LocalFree(IntPtr memory);
}

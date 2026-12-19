// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Atrium.Tool.Backup;

/// <summary>
/// The real path of an already opened file, taken from its handle (GetFinalPathNameByHandle). A check by path before the open can be
/// swapped for a junction in between; the handle cannot, so the packer compares this path with the path it expected.
/// </summary>
[SupportedOSPlatform("windows")]
public static class FinalPath
{
    private const int InitialLength = 520;
    private const uint NormalizedName = 0;
    private const string LongPrefix = @"\\?\";

    public static string Of(SafeFileHandle handle)
    {
        var buffer = new StringBuilder(InitialLength);
        var length = GetFinalPathNameByHandleW(handle, buffer, (uint)buffer.Capacity, NormalizedName);
        if (length >= buffer.Capacity)
        {
            buffer = new StringBuilder((int)length + 1);
            length = GetFinalPathNameByHandleW(handle, buffer, (uint)buffer.Capacity, NormalizedName);
        }

        if (length == 0)
        {
            throw new IOException("The real path of an opened file could not be read.", Marshal.GetLastWin32Error());
        }

        var path = buffer.ToString();
        return path.StartsWith(LongPrefix, StringComparison.Ordinal) ? path[LongPrefix.Length..] : path;
    }

    public static bool IsExpected(SafeFileHandle handle, string expectedFullPath) =>
        string.Equals(Of(handle), Path.GetFullPath(expectedFullPath), StringComparison.OrdinalIgnoreCase);

    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern uint GetFinalPathNameByHandleW(SafeFileHandle handle, StringBuilder path, uint length, uint flags);
}

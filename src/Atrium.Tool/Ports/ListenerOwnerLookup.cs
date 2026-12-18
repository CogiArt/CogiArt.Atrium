// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Atrium.Tool.Ports;

/// <summary>
/// Lists the process ids of every TCP listener (IPv4 and IPv6, any address) on a port, from the Windows TCP owner table; needs no
/// administrator rights.
/// </summary>
[SupportedOSPlatform("windows")]
public static class ListenerOwnerLookup
{
    private const int AddressFamilyIpv4 = 2;
    private const int AddressFamilyIpv6 = 23;
    private const int TableOwnerPidListener = 3;
    private const int NoError = 0;
    private const int InsufficientBuffer = 122;
    private const int EntryCountSize = 4;
    private const int Ipv4RowSize = 24;
    private const int Ipv4PortOffset = 8;
    private const int Ipv4PidOffset = 20;
    private const int Ipv6RowSize = 56;
    private const int Ipv6PortOffset = 20;
    private const int Ipv6PidOffset = 52;
    private const int ByteMask = 0xFF;
    private const int BitsPerByte = 8;

    public static IReadOnlyList<int> ListenerProcessIds(int port) =>
        Rows(AddressFamilyIpv4, Ipv4RowSize, Ipv4PortOffset, Ipv4PidOffset, port)
            .Concat(Rows(AddressFamilyIpv6, Ipv6RowSize, Ipv6PortOffset, Ipv6PidOffset, port))
            .Distinct()
            .ToList();

    private static List<int> Rows(int family, int rowSize, int portOffset, int pidOffset, int port)
    {
        var size = 0;
        var result = GetExtendedTcpTable(IntPtr.Zero, ref size, false, family, TableOwnerPidListener, 0);
        while (true)
        {
            if (result != InsufficientBuffer && result != NoError)
            {
                throw new InvalidOperationException($"GetExtendedTcpTable failed with {result}.");
            }

            var buffer = Marshal.AllocHGlobal(size);
            try
            {
                result = GetExtendedTcpTable(buffer, ref size, false, family, TableOwnerPidListener, 0);
                if (result == InsufficientBuffer)
                {
                    continue;
                }

                if (result != NoError)
                {
                    throw new InvalidOperationException($"GetExtendedTcpTable failed with {result}.");
                }

                var count = Marshal.ReadInt32(buffer);
                var pids = new List<int>();
                for (var index = 0; index < count; index++)
                {
                    var row = buffer + EntryCountSize + (index * rowSize);
                    var raw = Marshal.ReadInt32(row + portOffset);
                    var rowPort = ((raw & ByteMask) << BitsPerByte) | ((raw >> BitsPerByte) & ByteMask);
                    if (rowPort == port)
                    {
                        pids.Add(Marshal.ReadInt32(row + pidOffset));
                    }
                }

                return pids;
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
            }
        }
    }

    [DllImport("iphlpapi.dll", SetLastError = false)]
    private static extern int GetExtendedTcpTable(IntPtr table, ref int size, bool sort, int addressFamily, int tableClass, int reserved);
}

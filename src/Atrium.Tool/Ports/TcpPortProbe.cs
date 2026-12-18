// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace Atrium.Tool.Ports;

/// <summary>
/// A port is free when no TCP listener on any address uses it and a listener on 127.0.0.1 can bind it, which also catches ports in
/// Hyper-V or WSL excluded ranges (as Distill's Test-DistillPortFree).
/// </summary>
public sealed class TcpPortProbe : IPortProbe
{
    public bool IsFree(int port)
    {
        if (IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Any(endpoint => endpoint.Port == port))
        {
            return false;
        }

        var listener = new TcpListener(IPAddress.Loopback, port) { ExclusiveAddressUse = true };
        try
        {
            listener.Start();
            return true;
        }
        catch (SocketException)
        {
            return false;
        }
        finally
        {
            listener.Stop();
        }
    }
}

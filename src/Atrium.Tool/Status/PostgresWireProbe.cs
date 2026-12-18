// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Net.Sockets;
using Atrium.Tool.Constants;

namespace Atrium.Tool.Status;

/// <summary>
/// Credential-free health probe: sends the PostgreSQL SSLRequest to the loopback port and counts the server as answering when it
/// replies with 'S' or 'N', the two answers only a PostgreSQL server gives. Any other reply, a refused connection or silence until the
/// timeout is unhealthy.
/// </summary>
public static class PostgresWireProbe
{
    private const byte SslAccepted = (byte)'S';
    private const byte SslRefused = (byte)'N';
    private static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(3);
    private static readonly byte[] SslRequest = [0, 0, 0, 8, 0x04, 0xD2, 0x16, 0x2F];

    public static bool Answers(int port) => Answers(port, DefaultTimeout);

    public static bool Answers(int port, TimeSpan timeout)
    {
        using var cancel = new CancellationTokenSource(timeout);
        try
        {
            using var client = new TcpClient();
            client.ConnectAsync(AtriumDefaults.LoopbackAddress, port, cancel.Token).AsTask().GetAwaiter().GetResult();
            var stream = client.GetStream();
            stream.WriteAsync(SslRequest, cancel.Token).AsTask().GetAwaiter().GetResult();
            var answer = new byte[1];
            var read = stream.ReadAsync(answer, cancel.Token).AsTask().GetAwaiter().GetResult();
            return read == 1 && answer[0] is SslAccepted or SslRefused;
        }
        catch (Exception failure) when (failure is SocketException or IOException or OperationCanceledException)
        {
            return false;
        }
    }
}

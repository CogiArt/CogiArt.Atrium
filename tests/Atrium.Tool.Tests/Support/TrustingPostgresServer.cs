// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace Atrium.Tool.Tests.Support;

public sealed class TrustingPostgresServer : IAsyncDisposable
{
    private const int SslRequestCode = 80877103;
    private const int GssEncRequestCode = 80877104;

    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly ConcurrentBag<Task> _clients = [];
    private readonly Task _serving;

    public TrustingPostgresServer()
    {
        _listener.Start();
        _serving = Task.Run(ServeClientsAsync);
    }

    public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;

    public async ValueTask DisposeAsync()
    {
        _listener.Stop();
        await _serving;
        await Task.WhenAll(_clients).WaitAsync(TimeSpan.FromSeconds(5));
    }

    private async Task ServeClientsAsync()
    {
        while (true)
        {
            TcpClient client;
            try
            {
                client = await _listener.AcceptTcpClientAsync();
            }
            catch (Exception stopped) when (stopped is SocketException or ObjectDisposedException or InvalidOperationException)
            {
                return;
            }

            _clients.Add(ServeQuietlyAsync(client));
        }
    }

    private static async Task ServeQuietlyAsync(TcpClient client)
    {
        using var owned = client;
        try
        {
            await ServeAsync(client);
        }
        catch (Exception closed) when (closed is IOException or SocketException)
        {
        }
    }

    private static async Task ServeAsync(TcpClient client)
    {
        var stream = client.GetStream();
        var header = new byte[8];
        while (true)
        {
            await stream.ReadExactlyAsync(header);
            var length = BinaryPrimitives.ReadInt32BigEndian(header);
            var code = BinaryPrimitives.ReadInt32BigEndian(header.AsSpan(4));
            if (code is SslRequestCode or GssEncRequestCode)
            {
                await stream.WriteAsync(new[] { (byte)'N' });
                continue;
            }

            await stream.ReadExactlyAsync(new byte[length - header.Length]);
            break;
        }

        await stream.WriteAsync(Message('R', [0, 0, 0, 0]));
        await stream.WriteAsync(ParameterStatus("server_version", "19.0"));
        await stream.WriteAsync(ParameterStatus("server_encoding", "UTF8"));
        await stream.WriteAsync(ParameterStatus("client_encoding", "UTF8"));
        await stream.WriteAsync(ParameterStatus("integer_datetimes", "on"));
        await stream.WriteAsync(ParameterStatus("standard_conforming_strings", "on"));
        await stream.WriteAsync(Message('K', [0, 0, 0, 1, 0, 0, 0, 2]));
        await stream.WriteAsync(Message('Z', [(byte)'I']));
        await stream.ReadAtLeastAsync(new byte[1], 1, throwOnEndOfStream: false);
    }

    private static byte[] ParameterStatus(string name, string value) =>
        Message('S', [.. Encoding.ASCII.GetBytes(name), 0, .. Encoding.ASCII.GetBytes(value), 0]);

    private static byte[] Message(char type, byte[] body)
    {
        var message = new byte[1 + sizeof(int) + body.Length];
        message[0] = (byte)type;
        BinaryPrimitives.WriteInt32BigEndian(message.AsSpan(1), sizeof(int) + body.Length);
        body.CopyTo(message, 1 + sizeof(int));
        return message;
    }
}

// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Net;
using System.Net.Sockets;
using Atrium.Tool.Status;
using Shouldly;

namespace Atrium.Tool.Tests.Status;

[TestFixture]
public class PostgresWireProbeTests
{
    private static readonly byte[] SslRequest = [0, 0, 0, 8, 0x04, 0xD2, 0x16, 0x2F];

    [TestCase((byte)'N', true)]
    [TestCase((byte)'S', true)]
    [TestCase((byte)'H', false)]
    public async Task Answer_to_the_ssl_request_decides(byte answer, bool expected)
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var server = Task.Run(async () =>
        {
            using var client = await listener.AcceptTcpClientAsync();
            var stream = client.GetStream();
            var request = new byte[SslRequest.Length];
            await stream.ReadExactlyAsync(request);
            request.ShouldBe(SslRequest);
            await stream.WriteAsync(new[] { answer });
        });

        PostgresWireProbe.Answers(port).ShouldBe(expected);
        await server;
    }

    [Test]
    public void Nobody_listening_is_false()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();

        PostgresWireProbe.Answers(port).ShouldBeFalse();
    }

    [Test]
    public void Silent_listener_times_out_as_false()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;

        PostgresWireProbe.Answers(port, TimeSpan.FromMilliseconds(300)).ShouldBeFalse();
    }
}

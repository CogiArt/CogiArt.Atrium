// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using System.Net;
using System.Net.Sockets;
using System.Runtime.Versioning;
using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Ports;
using Shouldly;

namespace Atrium.Tool.Tests.Ports;

[TestFixture]
public class PortAllocatorTests
{
    private const int First = AtriumDefaults.PostgresFirstPort;
    private const int Width = AtriumDefaults.PostgresPortSearchWidth;

    [Test]
    public void Allocates_first_free_port_in_window()
    {
        PortAllocator.Allocate(First, Width, new FakePortProbe(5580, 5581)).ShouldBe(5582);
    }

    [Test]
    public void Speech_window_allocates_from_5575()
    {
        PortAllocator.Allocate(AtriumDefaults.SpeechFirstPort, AtriumDefaults.SpeechPortSearchWidth, new FakePortProbe()).ShouldBe(5575);
    }

    [Test]
    public void Window_exhausted_exits_7()
    {
        var busy = Enumerable.Range(First, Width).ToArray();

        var failure = Should.Throw<AtriumToolException>(() => PortAllocator.Allocate(First, Width, new FakePortProbe(busy)));

        failure.Code.ShouldBe(AtriumExitCode.PortProblem);
        failure.Message.ShouldContain("5580");
        failure.Message.ShouldContain("5629");
    }

    [TestCase(5570, 60)]
    [TestCase(5574, 1)]
    [TestCase(5439, 10)]
    [TestCase(5580, 51)]
    public void Never_returns_5574_or_Klacks_ports(int first, int width)
    {
        Should.Throw<ArgumentException>(() => PortAllocator.Allocate(first, width, new FakePortProbe()));
    }

    [Test]
    public void Recorded_port_is_kept_even_if_lower_port_is_free()
    {
        var probe = new FakePortProbe();

        PortAllocator.Keep(5583, probe, _ => null, AtriumNames.PostgresService).ShouldBe(5583);
        probe.Probed.ShouldBe([5583]);
    }

    [Test]
    public void Recorded_port_held_by_foreign_process_exits_7_with_name()
    {
        var failure = Should.Throw<AtriumToolException>(() =>
            PortAllocator.Keep(5580, new FakePortProbe(5580), _ => "squatter", AtriumNames.PostgresService));

        failure.Code.ShouldBe(AtriumExitCode.PortProblem);
        failure.Message.ShouldContain("squatter");
        failure.Message.ShouldContain("5580");
    }

    [Test]
    public void Recorded_port_held_by_unknown_process_exits_7()
    {
        Should.Throw<AtriumToolException>(() => PortAllocator.Keep(5580, new FakePortProbe(5580), _ => null, AtriumNames.PostgresService))
            .Code.ShouldBe(AtriumExitCode.PortProblem);
    }

    [Test]
    public void Recorded_port_held_by_AtriumPostgres_is_ok()
    {
        PortAllocator.Keep(5580, new FakePortProbe(5580), _ => AtriumNames.PostgresService, AtriumNames.PostgresService).ShouldBe(5580);
    }

    [Test]
    public void Tcp_probe_sees_a_loopback_listener()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;

        new TcpPortProbe().IsFree(port).ShouldBeFalse();
    }

    [Test]
    public void Tcp_probe_sees_a_listener_on_any_address()
    {
        using var listener = new TcpListener(IPAddress.Any, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;

        new TcpPortProbe().IsFree(port).ShouldBeFalse();
    }

    [Test]
    public void Tcp_probe_reports_a_closed_port_as_free()
    {
        int port;
        using (var listener = new TcpListener(IPAddress.Loopback, 0))
        {
            listener.Start();
            port = ((IPEndPoint)listener.LocalEndpoint).Port;
        }

        new TcpPortProbe().IsFree(port).ShouldBeTrue();
    }

    [Test]
    [Platform("Win")]
    [SupportedOSPlatform("windows")]
    public void Listener_owner_lookup_finds_this_process()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;

        ListenerOwnerLookup.ListenerProcessIds(port).ShouldContain(Environment.ProcessId);
    }
}

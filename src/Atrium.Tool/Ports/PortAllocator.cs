// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Cli;
using Atrium.Tool.Constants;

namespace Atrium.Tool.Ports;

/// <summary>
/// Chooses Atrium's ports once and checks the recorded port on every later ensure. Only the two Atrium windows can be searched
/// (PostgreSQL 5580-5629, speech 5575-5579), so the reserved sign-in port 5574 and the ports of the other products on the machine are never chosen.
/// </summary>
public static class PortAllocator
{
    private static readonly (int First, int Width)[] Windows =
    [
        (AtriumDefaults.PostgresFirstPort, AtriumDefaults.PostgresPortSearchWidth),
        (AtriumDefaults.SpeechFirstPort, AtriumDefaults.SpeechPortSearchWidth),
    ];

    public static int Allocate(int first, int width, IPortProbe probe)
    {
        if (!Windows.Contains((first, width)))
        {
            throw new ArgumentException($"{first}+{width} is not an Atrium port window.", nameof(first));
        }

        for (var port = first; port < first + width; port++)
        {
            if (probe.IsFree(port))
            {
                return port;
            }
        }

        throw new AtriumToolException(
            AtriumExitCode.PortProblem, $"No free port between {first} and {first + width - 1}; nothing was changed.");
    }

    public static int Keep(int recorded, IPortProbe probe, Func<int, string?> ownerOf, string expectedService)
    {
        if (probe.IsFree(recorded))
        {
            return recorded;
        }

        var owner = ownerOf(recorded);
        if (string.Equals(owner, expectedService, StringComparison.OrdinalIgnoreCase))
        {
            return recorded;
        }

        throw new AtriumToolException(
            AtriumExitCode.PortProblem,
            $"The recorded port {recorded} of {expectedService} is used by {owner ?? "an unknown process"}; nothing was changed.");
    }
}

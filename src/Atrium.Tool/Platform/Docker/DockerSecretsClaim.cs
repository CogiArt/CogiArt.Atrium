// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

namespace Atrium.Tool.Platform.Docker;

/// <summary>
/// A secrets folder taken away from the app. Disposing puts the original owner and mode back, unless <see cref="HandOver"/> gave the
/// folder to the app after a successful write.
/// </summary>
/// <param name="handOver">Gives the folder to the app.</param>
/// <param name="restore">Puts the original owner and mode back.</param>
public sealed class DockerSecretsClaim(Action handOver, Action restore) : IDisposable
{
    private bool _handedOver;

    public void HandOver()
    {
        handOver();
        _handedOver = true;
    }

    public void Dispose()
    {
        if (!_handedOver)
        {
            restore();
        }
    }
}

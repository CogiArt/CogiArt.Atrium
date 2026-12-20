// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

namespace Atrium.Tool.Speech;

/// <summary>
/// What the model remover needs from the platform's service manager: ask whether the speech service exists and stop or start it.
/// </summary>
public interface ISpeechServiceControl
{
    bool Exists();

    void Stop(TimeSpan timeout);

    void Start(TimeSpan timeout);
}

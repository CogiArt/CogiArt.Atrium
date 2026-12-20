// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Constants;
using Atrium.Tool.Platform.Windows;

namespace Atrium.Tool.Speech;

/// <summary>
/// The speech service control on Windows: AtriumSpeech through the service control manager.
/// </summary>
/// <param name="services">Windows services.</param>
public sealed class WindowsSpeechServiceControl(IServiceManager services) : ISpeechServiceControl
{
    public bool Exists() => services.Exists(AtriumNames.SpeechService);

    public void Stop(TimeSpan timeout) => services.Stop(AtriumNames.SpeechService, timeout);

    public void Start(TimeSpan timeout) => services.Start(AtriumNames.SpeechService, timeout);
}

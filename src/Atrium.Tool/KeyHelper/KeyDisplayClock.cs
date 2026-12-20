// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

namespace Atrium.Tool.KeyHelper;

/// <summary>
/// Decides when the key helper must wipe a shown recovery key: when the user has not touched the window for the idle time, the key
/// goes away and the helper starts over. Pure logic so it can be tested without a window.
/// </summary>
/// <param name="time">Clock.</param>
/// <param name="idle">How long the window may stay untouched while a key is shown.</param>
public sealed class KeyDisplayClock(TimeProvider time, TimeSpan idle)
{
    public static readonly TimeSpan DefaultIdle = TimeSpan.FromMinutes(3);

    private DateTimeOffset? _lastActivity;

    public void KeyShown() => _lastActivity = time.GetUtcNow();

    public void Touch()
    {
        if (_lastActivity is not null)
        {
            _lastActivity = time.GetUtcNow();
        }
    }

    public void KeyGone() => _lastActivity = null;

    public bool IsExpired => _lastActivity is { } last && time.GetUtcNow() - last >= idle;
}

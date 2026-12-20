// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.KeyHelper;
using Shouldly;

namespace Atrium.Tool.Tests.KeyHelper;

[TestFixture]
public class KeyDisplayClockTests
{
    private static readonly TimeSpan Idle = TimeSpan.FromMinutes(3);

    [Test]
    public void No_key_shown_never_expires()
    {
        var time = new SteppingClock();
        var clock = new KeyDisplayClock(time, Idle);

        time.Advance(TimeSpan.FromHours(1));

        clock.IsExpired.ShouldBeFalse();
    }

    [Test]
    public void A_shown_key_expires_after_the_idle_time()
    {
        var time = new SteppingClock();
        var clock = new KeyDisplayClock(time, Idle);
        clock.KeyShown();

        time.Advance(Idle - TimeSpan.FromSeconds(1));
        clock.IsExpired.ShouldBeFalse();
        time.Advance(TimeSpan.FromSeconds(1));

        clock.IsExpired.ShouldBeTrue();
    }

    [Test]
    public void Activity_restarts_the_idle_time()
    {
        var time = new SteppingClock();
        var clock = new KeyDisplayClock(time, Idle);
        clock.KeyShown();
        time.Advance(Idle - TimeSpan.FromSeconds(1));

        clock.Touch();
        time.Advance(Idle - TimeSpan.FromSeconds(1));

        clock.IsExpired.ShouldBeFalse();
    }

    [Test]
    public void Once_the_key_is_gone_touching_does_not_start_the_clock()
    {
        var time = new SteppingClock();
        var clock = new KeyDisplayClock(time, Idle);
        clock.KeyShown();
        clock.KeyGone();

        clock.Touch();
        time.Advance(Idle);

        clock.IsExpired.ShouldBeFalse();
    }

    private sealed class SteppingClock : TimeProvider
    {
        private DateTimeOffset _now = new(2026, 12, 20, 12, 0, 0, TimeSpan.Zero);

        public void Advance(TimeSpan by) => _now += by;

        public override DateTimeOffset GetUtcNow() => _now;
    }
}

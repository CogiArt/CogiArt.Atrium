// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Cli;
using Atrium.Tool.Constants;
using Atrium.Tool.Locking;
using Shouldly;

namespace Atrium.Tool.Tests.Locking;

[TestFixture]
public class ProvisioningLockTests
{
    private static readonly TimeSpan ShortWait = TimeSpan.FromMilliseconds(200);
    private static readonly TimeSpan LongWait = TimeSpan.FromSeconds(5);

    private string _directory = null!;
    private string _mutexName = null!;

    private string LockFile => Path.Combine(_directory, AtriumPaths.LockFile);

    [SetUp]
    public void SetUp()
    {
        _directory = Directory.CreateTempSubdirectory().FullName;
        _mutexName = "Local\\Atrium.Test." + Guid.NewGuid().ToString("N");
    }

    [TearDown]
    public void TearDown() => Directory.Delete(_directory, true);

    [Test]
    public void Second_acquire_times_out_with_exit_3()
    {
        using var first = Create().Acquire(LongWait);

        var failure = Should.Throw<AtriumToolException>(() => Create().Acquire(ShortWait));

        failure.Code.ShouldBe(AtriumExitCode.LockTimeout);
    }

    [Test]
    public void Release_lets_second_acquire_succeed()
    {
        Create().Acquire(LongWait).Dispose();

        using var second = Create().Acquire(ShortWait);
        second.ShouldNotBeNull();
    }

    [Test]
    public void Waiting_acquire_gets_the_lock_once_the_holder_releases()
    {
        var first = Create().Acquire(LongWait);
        var releaser = Task.Delay(ShortWait).ContinueWith(_ => first.Dispose(), TaskScheduler.Default);

        using var second = Create().Acquire(LongWait);

        releaser.Wait(LongWait).ShouldBeTrue();
    }

    [Test]
    public void Lock_file_held_by_another_handle_blocks_even_without_the_mutex()
    {
        using var foreign = new FileStream(LockFile, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);

        Should.Throw<AtriumToolException>(() => Create().Acquire(ShortWait)).Code.ShouldBe(AtriumExitCode.LockTimeout);
    }

    [Test]
    public void Release_works_from_another_thread()
    {
        var held = Create().Acquire(LongWait);

        Task.Run(held.Dispose).Wait(LongWait).ShouldBeTrue();

        using var again = Create().Acquire(ShortWait);
    }

    [Test]
    public void Abandoned_mutex_counts_as_acquired()
    {
        var owner = new Thread(() =>
        {
            var mutex = new Mutex(false, _mutexName);
            mutex.WaitOne();
            GC.KeepAlive(mutex);
        });
        owner.Start();
        owner.Join();

        using var acquired = Create().Acquire(ShortWait);
        acquired.ShouldNotBeNull();
    }

    [Test]
    public void File_lock_alone_serialises_on_linux_style_lock()
    {
        using var first = new LinuxProvisioningLock(LockFile).Acquire(LongWait);

        Should.Throw<AtriumToolException>(() => new LinuxProvisioningLock(LockFile).Acquire(ShortWait))
            .Code.ShouldBe(AtriumExitCode.LockTimeout);
    }

    [Test]
    public void Missing_folder_fails_at_once_and_not_as_a_lock_timeout()
    {
        var missing = Path.Combine(_directory, "missing", AtriumPaths.LockFile);
        var watch = System.Diagnostics.Stopwatch.StartNew();

        var failure = Should.Throw<Exception>(() => new LinuxProvisioningLock(missing).Acquire(LongWait));

        (failure is AtriumToolException { Code: AtriumExitCode.LockTimeout }).ShouldBeFalse();
        watch.Elapsed.ShouldBeLessThan(LongWait);
    }

    [Test]
    public void Negative_wait_is_refused()
    {
        Should.Throw<ArgumentOutOfRangeException>(() => Create().Acquire(TimeSpan.FromSeconds(-5)));
    }

    [Test]
    public void Disposing_twice_is_harmless()
    {
        var held = Create().Acquire(LongWait);
        held.Dispose();

        Should.NotThrow(held.Dispose);
    }

    private WindowsProvisioningLock Create() => new(_mutexName, LockFile);
}

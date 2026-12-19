// Copyright (c) Heribert Gasparoli. SPDX-License-Identifier: AGPL-3.0-only

using Atrium.Tool.Backup;
using Shouldly;

namespace Atrium.Tool.Tests.Backup;

[TestFixture]
public class BackupRetentionTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 20, 12, 0, 0, TimeSpan.Zero);

    [Test]
    public void Retention_prunes_only_expired()
    {
        var old = File("nightly", 20);
        var fresh = File("nightly", 3);
        var newest = File("nightly", 1);

        BackupRetention.Expired([old, fresh, newest], Now, 14).ShouldBe([old]);
    }

    [Test]
    public void Never_deletes_the_newest_backup_even_when_old()
    {
        var only = File("nightly", 40);
        var older = File("nightly", 50);

        BackupRetention.Expired([only, older], Now, 14).ShouldBe([older]);
        BackupRetention.Expired([only], Now, 14).ShouldBeEmpty();
    }

    [Test]
    public void Pre_backup_stays_until_14_days_after_the_next_nightly()
    {
        var pre = File("pre-app-update", 30);
        var nightlyAfter = File("nightly", 20);
        var nightlyRecent = File("nightly", 1);

        BackupRetention.Expired([pre, nightlyAfter, nightlyRecent], Now, 14).ShouldBe([pre, nightlyAfter], ignoreOrder: true);
        BackupRetention.Expired([pre, File("nightly", 10), nightlyRecent], Now, 14).ShouldBeEmpty();
        BackupRetention.Expired([pre, nightlyRecent], Now, 14).ShouldBeEmpty();
    }

    [Test]
    public void Pre_backup_without_a_following_nightly_is_kept()
    {
        var pre = File("pre-delete", 90);
        var newer = File("pre-upgrade", 80);

        BackupRetention.Expired([pre, newer], Now, 14).ShouldBeEmpty();
    }

    [TestCase("pre-upgrade")]
    [TestCase("pre-delete")]
    public void Pre_upgrade_and_pre_delete_of_the_last_24_hours_are_kept_even_with_a_newer_backup(string reason)
    {
        var recent = new BackupFileName("pennino", Now.AddHours(-3), reason);
        var newer = new BackupFileName("pennino", Now.AddHours(-1), "pre-restore");
        var oldNightlyAfter = new BackupFileName("pennino", Now.AddHours(-2), "nightly");

        BackupRetention.Expired([recent, newer, oldNightlyAfter], Now, 0).ShouldNotContain(recent);
    }

    [Test]
    public void App_made_follows_the_nightly_age()
    {
        var old = File("app-made", 20);
        var fresh = File("app-made", 2);
        var newest = File("nightly", 1);

        BackupRetention.Expired([old, fresh, newest], Now, 14).ShouldBe([old]);
    }

    [Test]
    public void File_name_round_trips_and_a_foreign_name_does_not_parse()
    {
        var name = new BackupFileName("pennino", new DateTimeOffset(2026, 12, 18, 2, 41, 7, TimeSpan.Zero), "pre-app-update");

        name.FileName.ShouldBe("pennino-20261218-024107-pre-app-update.atrbak");
        BackupFileName.TryParse(name.FileName).ShouldBe(name);
        BackupFileName.TryParse("pennino-20261218-024107-whatever.atrbak").ShouldBeNull();
        BackupFileName.TryParse("../pennino-20261218-024107-nightly.atrbak").ShouldBeNull();
        BackupFileName.TryParse("pennino-20261218-024107-nightly.atrbak.partial").ShouldBeNull();
    }

    private static BackupFileName File(string reason, int daysAgo) => new("pennino", Now.AddDays(-daysAgo), reason);
}
